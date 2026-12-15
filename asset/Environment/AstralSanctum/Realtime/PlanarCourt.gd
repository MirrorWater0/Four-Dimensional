@tool
extends Node3D
## Reflect the active camera across the court (local Y=0). Layer 2 is reserved for the
## receiving pavement, so the reflection also works for objects outside the main screen.
@export_range(0.25, 1.0, 0.05) var reflection_scale := 0.72
## 0 keeps the standalone view fully live; battle reuses the last mirror image between captures.
@export_range(0, 60, 1) var reflection_fps := 0:
	set(value):
		reflection_fps = clampi(value, 0, 60)
		if _mirror_policy_ready:
			_apply_mirror_policy()
var _mirror_policy_ready := false
var _mirror_default_aa: Viewport.ScreenSpaceAA
var _mirror_default_msaa: Viewport.MSAA
var _mirror_default_attributes: CameraAttributes
var _mirror_default_mode: SubViewport.UpdateMode
var _mirror_fast_attributes: CameraAttributesPractical
var _mirror_elapsed := 0.0
var _mirror_first_frame := true
## Overrides for the battle view; the standalone presentation keeps its original look.
@export_range(0.5, 1.0, 0.01) var lighting_scale := 1.0
## Brightness of the visible sky dome only. Does not change the court lights or global exposure.
@export_range(0.0, 3.0, 0.05) var sky_brightness := 1.0:
	set(value):
		sky_brightness = value
		if is_instance_valid(_sky_dome):
			_sky_dome.set_instance_shader_parameter(&"sky_brightness", value)
var local_floors: Array[ShaderMaterial] = []
## Marble and grout only. 1.0 restores the original finish; lower values also soften the live reflection.
@export_range(0.0, 1.0, 0.01) var floor_brightness := 1.0:
	set(value):
		floor_brightness = clampf(value, 0.0, 1.0)
		for surface in local_floors:
			surface.set_shader_parameter(&"floor_brightness", floor_brightness)
@export var court_irradiance: Texture2D
## A Cycles render from this scene's fixed camera, applied to the static depth geometry.
@export var cycles_plate: Texture2D
## The battle-camera bake includes the distant city, aerosol and side lighting.
@export var baked_city_lighting := false
## Position-only silhouette mesh for the prelit battle camera. Other views use the original meshes.
@export var battle_masonry: ArrayMesh
## Scales moving reflections only, without darkening the painted pavement or changing the standalone finish.
@export_range(0.0, 1.0, 0.01) var plate_reflection_strength := 1.0
const CYCLES_PLATE_SHADER := preload("res://asset/Environment/AstralSanctum/Realtime/BattlePlate.gdshader")
const LIVE_REFLECTION_LAYER := 4
var _using_cycles_plate := false
var _sky_dome: MeshInstance3D
var _motion_materials: Array[ShaderMaterial] = []
## Zero pauses the drifting fragments, beam pulses and eclipse currents.
@export_range(0.0, 1.0, 0.05) var motion_strength := 1.0:
	set(value):
		motion_strength = clampf(value, 0.0, 1.0)
		for material in _motion_materials:
			material.set_shader_parameter(&"motion_strength", motion_strength)
@onready var mirror: SubViewport = $Reflection
@onready var reflected_camera: Camera3D = $Reflection/ReflectedCamera
@onready var hero: Camera3D = $HeroCamera
@onready var world_environment: WorldEnvironment = $Environment
@onready var beam_heart := $Model.find_child("BeamHeart", true, false) as MeshInstance3D
@onready var beam_terminal := $Model.find_child("BeamTerminal", true, false) as Node3D
@onready var eclipse := $Model.find_child("*lithosphere", true, false) as MeshInstance3D
@onready var pulse_train: Node3D = $PulseTrain
@onready var eclipse_dial: MeshInstance3D = $EclipseDial
@onready var dial_rest := eclipse_dial.transform
var rock_rafts: Array[MeshInstance3D] = []
var _fragments: Array[MeshInstance3D] = []
var _fragment_rests: Array[Transform3D] = []
var _fragment_phases: Array[float] = []
var cycle := 0.0


func _ready() -> void:
	var editor_preview := Engine.is_editor_hint()
	_using_cycles_plate = cycles_plate != null and not editor_preview
	if editor_preview:
		# The editor can have several independent inspection cameras. A screen-space
		# reflection rendered for HeroCamera cannot be shared among those views.
		# Set the RID only: never serialize an editor-only update mode into the scene.
		RenderingServer.viewport_set_update_mode(mirror.get_viewport_rid(), RenderingServer.VIEWPORT_UPDATE_DISABLED)
	for i in range(4):
		var raft := $Model.find_child("DriftRaft%d" % i, true, false) as MeshInstance3D
		if raft != null:
			rock_rafts.append(raft)
	for child in $Model.find_children("RelicDebris*", "MeshInstance3D", true, false):
		var fragment := child as MeshInstance3D
		_fragments.append(fragment)
		_fragment_rests.append(fragment.transform)
		var piece_number := String(fragment.name).trim_prefix("RelicDebris").to_int()
		_fragment_phases.append(piece_number * 2.399963)
	if lighting_scale < 1.0 and not editor_preview:
		var grade := world_environment.environment.duplicate() as Environment
		grade.tonemap_exposure *= lighting_scale
		world_environment.environment = grade
	var projected_surface: ShaderMaterial
	if _using_cycles_plate:
		projected_surface = _apply_cycles_plate()

	# Materials are local overrides so the reflection texture and settings never leak to other scenes.
	var mapped := {}
	for child in find_children("*", "MeshInstance3D", true, false):
		var inst := child as MeshInstance3D
		if inst.mesh == null:
			continue
		if projected_surface != null and inst.material_override == projected_surface:
			continue
		for i in inst.mesh.get_surface_count():
			var source := inst.mesh.surface_get_material(i) as ShaderMaterial
			if source == null or source.shader == null:
				continue
			var key := source.resource_name
			var floor_surface := inst.layers == 2 and (key.begins_with("Mirror") or key == "Grout")
			var profile := source.shader.resource_path.get_file()
			if profile == "SkyVault.gdshader":
				_sky_dome = inst
				inst.set_instance_shader_parameter(&"sky_brightness", sky_brightness)
			var dust := "dust of stars" in String(inst.name).to_lower()
			var daylight := profile == "Scattering.gdshader" and (
				key in ["GateHaze", "Daybreak"] or (key == "HaloRose" and inst.position.y < 3.0)
			)
			var styled := (
				profile == "SkyVault.gdshader" or profile == "CloudBanks.gdshader" or profile == "Scattering.gdshader"
				or (profile == "Aether.gdshader" and (dust or key in ["Core", "Violet", "Azure"]))
			)
			if not floor_surface and not styled:
				continue
			var variant := "%d:%s:%s" % [source.get_instance_id(), dust, daylight]
			if not mapped.has(variant):
				var surface := source.duplicate() as ShaderMaterial
				if not floor_surface:
					surface.set_shader_parameter("motion_strength", 0.0 if daylight else motion_strength)
					if not daylight:
						_motion_materials.append(surface)
				if floor_surface:
					surface.set_shader_parameter(&"floor_brightness", floor_brightness)
					if court_irradiance != null:
						surface.set_shader_parameter(&"court_irradiance", court_irradiance)
						surface.set_shader_parameter(&"use_baked_irradiance", true)
					if not editor_preview and key != "Grout":
						surface.set_shader_parameter("reflected_world", mirror.get_texture())
						surface.set_shader_parameter("use_planar_reflection", true)
					local_floors.append(surface)
				elif profile == "CloudBanks.gdshader":
					surface.set_shader_parameter("light_level", lerpf(lighting_scale, 1.0, 0.25))
				elif profile == "Scattering.gdshader":
					surface.set_shader_parameter("light_level", 0.24 if daylight else 1.0)
				elif profile == "Aether.gdshader":
					surface.set_shader_parameter("light_level", lerpf(lighting_scale, 1.0, 0.3))
					surface.set_shader_parameter("float_dust", dust)
				mapped[variant] = surface
			inst.set_surface_override_material(i, mapped[variant])
	if not editor_preview:
		# The floor samples scene-linear radiance and tonemaps it once in the main view.
		var mirror_environment := world_environment.environment.duplicate() as Environment
		mirror_environment.tonemap_mode = Environment.TONE_MAPPER_LINEAR
		mirror_environment.tonemap_exposure = 1.0
		mirror_environment.ssao_enabled = false
		mirror_environment.glow_enabled = false
		if _using_cycles_plate:
			# The plate already includes reflections of the static scene.
			mirror.transparent_bg = true
			mirror_environment.background_mode = Environment.BG_CLEAR_COLOR
			reflected_camera.cull_mask = LIVE_REFLECTION_LAYER
		reflected_camera.environment = mirror_environment
		_mirror_default_aa = mirror.screen_space_aa
		_mirror_default_msaa = mirror.msaa_3d
		_mirror_default_attributes = reflected_camera.attributes
		_mirror_default_mode = mirror.render_target_update_mode
		_mirror_policy_ready = true
		_apply_mirror_policy()
		_update_mirror()

static func is_static_masonry(mesh: MeshInstance3D) -> bool:
	return mesh.get_parent().name in [&"Nave", &"Cloisters", &"Orrery"] and mesh.name != &"BeamHeart"

func _apply_cycles_plate() -> ShaderMaterial:
	var grade := world_environment.environment.duplicate() as Environment
	# The plate already contains Blender's display transform.
	grade.tonemap_mode = Environment.TONE_MAPPER_LINEAR
	grade.tonemap_exposure = 1.0
	grade.fog_enabled = false
	grade.ssao_enabled = false
	# Keep the moving scenery in the same style as the selected plate, per stage instance.
	var cel_shaded := cycles_plate.has_meta(&"cel_shaded")
	if cel_shaded:
		# The starfield has no west sun. Suppress its amber shaft in both views.
		$Illumination/WestGalleryShaft.hide()
		$Illumination/WestClerestory.light_color = Color(0.72, 0.82, 1.0)
		if eclipse != null:
			eclipse.set_instance_shader_parameter(&"cel_shaded", true)
	if baked_city_lighting:
		# The moving stone uses scene lights. Match the west sun and eclipse fill in the bake.
		var sun: DirectionalLight3D = $Illumination/WestMoon
		sun.look_at(sun.global_position + Vector3(46, -25, 35), Vector3.UP)
		sun.light_color = Color(0.76, 0.86, 1.0)
		sun.light_energy = 0.72
		grade.ambient_light_energy = 0.09
		$Illumination/AxialLight.light_energy = 2.1
		$Illumination/BlueFill.light_energy = 0.28
		$Illumination/EclipseBeamLight.light_color = Color(0.69, 0.62, 1.0)
	world_environment.environment = grade
	world_environment.camera_attributes = null
	$GroundClouds.hide()

	var surface := ShaderMaterial.new()
	surface.shader = CYCLES_PLATE_SHADER
	surface.set_shader_parameter(&"cycles_plate", cycles_plate)
	surface.set_shader_parameter(&"baked_city_lighting", baked_city_lighting)
	if baked_city_lighting:
		$ChoirCity.material_override = surface
	surface.set_shader_parameter(&"reflection_strength", plate_reflection_strength)
	surface.set_shader_parameter(&"reflected_world", mirror.get_texture())

	var use_batch := baked_city_lighting and battle_masonry != null
	if use_batch:
		var shell := MeshInstance3D.new()
		shell.name = "BattleMasonry"
		shell.mesh = battle_masonry
		shell.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		shell.material_override = surface
		add_child(shell)

	for child in $Model.find_children("*", "MeshInstance3D", true, false):
		var mesh := child as MeshInstance3D
		if use_batch and is_static_masonry(mesh):
			mesh.hide()
			continue
		var part := String(mesh.name)
		var group := String(mesh.get_parent().name)
		var visible_sky := part.contains("continuous cloud vault")
		var rock := part.begins_with("DriftRaft") or part.begins_with("RelicDebris")
		var live_element := (
			group == "WorldAndFlux" or part == "BeamHeart" or rock or part.begins_with("Flux")
			or part.contains("localized corona")
		)
		if live_element:
			if rock and cel_shaded:
				mesh.set_instance_shader_parameter(&"cel_shaded", true)
			if rock and baked_city_lighting:
				mesh.set_instance_shader_parameter(&"cinematic_light", true)
			if not part.contains("dust of stars"):
				mesh.layers |= LIVE_REFLECTION_LAYER
			continue
		if group == "Atmosphere" and not visible_sky:
			mesh.hide()
			continue
		mesh.material_override = surface
		if visible_sky:
			mesh.set_instance_shader_parameter(&"sky_vault", true)
		if mesh.layers == 2 and mesh.mesh != null:
			for i in mesh.mesh.get_surface_count():
				var material := mesh.mesh.surface_get_material(i)
				if material != null and material.resource_name.begins_with("Mirror"):
					mesh.set_instance_shader_parameter(&"reflects_live", true)
					break
	return surface

func _process(delta: float) -> void:
	var preview := Engine.is_editor_hint()
	if _mirror_policy_ready:
		if reflection_fps > 0:
			_tick_battle_mirror(delta)
		else:
			_update_mirror()
	if motion_strength <= 0.0 or not is_visible_in_tree():
		return
	cycle += delta * motion_strength
	_pose(eclipse_dial, dial_rest * Transform3D(Basis(Vector3.UP, cycle * 0.018), Vector3.ZERO), preview)
	if eclipse != null:
		eclipse.set_instance_shader_parameter(&"mantle_phase", cycle)
	var fragment_axis := Vector3(0.51, 0.81, 0.26).normalized()
	for i in _fragments.size():
		var phase := _fragment_phases[i]
		var rest := _fragment_rests[i]
		var offset := Vector3(
			0.24 * (sin(cycle * 0.61 + phase) - sin(phase)),
			0.33 * (sin(cycle * 0.83 + phase) - sin(phase)),
			-0.18 * (cos(cycle * 0.49 + phase) - cos(phase))
		)
		var tilt := 0.26 * (sin(cycle * 0.57 + phase) - sin(phase))
		_pose(_fragments[i], Transform3D(Basis(fragment_axis, tilt) * rest.basis, rest.origin + offset), preview)
	for i in rock_rafts.size():
		var phase := i * 1.73
		var t := cycle * (0.54 + i * 0.065)
		var displacement := Vector3(0.35 * sin(t + phase), 0.62 * sin(t * 1.19 + phase), 0.18 * cos(t - phase))
		_pose(rock_rafts[i], Transform3D(rock_rafts[i].basis, displacement), preview)
	if beam_heart == null or beam_terminal == null:
		return
	var beam_start := pulse_train.to_local(beam_heart.global_position)
	var beam_end := pulse_train.to_local(beam_terminal.global_position)
	var beam_axis := (beam_end - beam_start).normalized()
	var beam_basis := Basis(Vector3.RIGHT, beam_axis, Vector3.RIGHT.cross(beam_axis))
	for i in pulse_train.get_child_count():
		var wave := pulse_train.get_child(i) as MeshInstance3D
		var u := fposmod(cycle / 4.2 + i * 0.5, 1.0)
		var fade := smoothstep(0.0, 0.12, u) * (1.0 - smoothstep(0.79, 1.0, u))
		var p := beam_start.lerp(beam_end, u)
		var r := (0.44 + 0.44 * sin(PI * u)) * maxf(fade, 0.005)
		_pose(wave, Transform3D(beam_basis * Basis.from_scale(Vector3(r, r * 0.58, r)), p), preview)
		if preview:
			RenderingServer.instance_set_visible(wave.get_instance(), fade > 0.01 and pulse_train.is_visible_in_tree())
		else:
			wave.visible = fade > 0.01

# Do not serialize a random frame when the artist saves the scene in the 3D editor.
func _pose(mesh: MeshInstance3D, local_pose: Transform3D, preview: bool) -> void:
	if preview:
		RenderingServer.instance_set_transform(mesh.get_instance(), mesh.get_parent_node_3d().global_transform * local_pose)
	else:
		mesh.transform = local_pose

func _apply_mirror_policy() -> void:
	_mirror_first_frame = true
	_mirror_elapsed = 0.0
	var limited := reflection_fps > 0
	if limited and _mirror_fast_attributes == null:
		# Keep the world's distance fog, but don't repeat the main camera's bokeh on a small reflection.
		_mirror_fast_attributes = CameraAttributesPractical.new()
	reflected_camera.attributes = _mirror_fast_attributes if limited else _mirror_default_attributes
	mirror.screen_space_aa = Viewport.SCREEN_SPACE_AA_DISABLED if limited else _mirror_default_aa
	mirror.msaa_3d = Viewport.MSAA_DISABLED if limited else _mirror_default_msaa
	mirror.render_target_update_mode = SubViewport.UPDATE_DISABLED if limited else _mirror_default_mode

func _tick_battle_mirror(delta: float) -> void:
	var parent_view := get_viewport() as SubViewport
	if parent_view != null:
		var display := parent_view.get_parent() as CanvasItem
		if parent_view.render_target_update_mode == SubViewport.UPDATE_DISABLED or (display != null and not display.is_visible_in_tree()):
			_mirror_first_frame = true
			_mirror_elapsed = 0.0
			return
	_mirror_elapsed += delta
	var interval := 1.0 / float(reflection_fps)
	if _mirror_first_frame or _mirror_elapsed >= interval:
		_mirror_first_frame = false
		_mirror_elapsed = fmod(_mirror_elapsed, interval)
		_update_mirror()
		mirror.render_target_update_mode = SubViewport.UPDATE_ONCE

func _update_mirror() -> void:
	if not is_instance_valid(mirror) or not is_inside_tree():
		return
	var vp := get_viewport()
	var cam := vp.get_camera_3d()
	if cam == null: cam = hero
	var size_px := Vector2i(Vector2(vp.get_visible_rect().size) * reflection_scale).maxi(16)
	if mirror.size != size_px: mirror.size = size_px
	# Keep handedness by reflecting the forward vector and negating the reflected up vector.
	var plane_normal := global_basis.y.normalized()
	var eye := cam.global_position - 2.0 * plane_normal * plane_normal.dot(cam.global_position - global_position)
	var fwd := (-cam.global_basis.z).bounce(plane_normal)
	var up := -cam.global_basis.y.bounce(plane_normal)
	reflected_camera.global_transform = Transform3D(Basis.looking_at(fwd, up), eye)
	reflected_camera.keep_aspect = cam.keep_aspect
	reflected_camera.fov = cam.fov
	reflected_camera.near = cam.near
	reflected_camera.far = cam.far
