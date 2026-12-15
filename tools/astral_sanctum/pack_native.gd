extends SceneTree
const DST = "res://asset/Environment/AstralSanctum/Realtime/"
const ARCH_SLOTS := {"Basalt": "PrismBody", "Ash": "PrismFlute", "Slate": "PrismSmoke", "Lapis": "PrismViolet"}
const COLUMN_SLOTS := {"Basalt": "ColumnPearlGrey", "Ash": "ColumnIvory", "Slate": "ColumnGraphite", "Lapis": "ColumnSilver"}
var failures := 0

# Columns use a distinct marble palette from the curved archivolts and rubble.
func is_column(inst: MeshInstance3D) -> bool:
	var group := String(inst.get_parent().name)
	var part := String(inst.name).to_lower()
	if group == "Nave":
		return part.contains("pier") or part.contains("lancet posts") or part.contains("foundation")
	if group == "Cloisters":
		return part.contains("abutment") or part.contains("campanile")
	return group == "Court" and part.contains("stylobate")


func is_architecture(inst: MeshInstance3D) -> bool:
	var group := String(inst.get_parent().name)
	var part := String(inst.name)
	match group:
		"Nave": return true
		"Cloisters": return not part.begins_with("Horizon")
		"Court": return part.contains("stylobate")
	return false

func problem(what: String) -> void:
	push_error(what)
	failures += 1

func save_hdr_atlas(src: String, id: String) -> void:
	var image := Image.load_from_file(src + id + ".exr")
	if not image or image.is_empty():
		problem("Missing HDR atlas " + id)
		return
	image.convert(Image.FORMAT_RGBE9995)
	image.generate_mipmaps()
	var tex := ImageTexture.create_from_image(image)
	var err := ResourceSaver.save(tex, DST + id + ".res", ResourceSaver.FLAG_COMPRESS)
	if err:
		problem("Saving %s: %d" % [id, err])

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.has("--stone-relief-only"):
		var relief_path := DST + "Fields/marble_fields"
		var image := Image.load_from_file(ProjectSettings.globalize_path(relief_path + ".png"))
		if image == null or image.is_empty():
			problem("Missing marble relief source PNG")
		else:
			image.generate_mipmaps()
			var texture := ImageTexture.create_from_image(image)
			if ResourceSaver.save(texture, relief_path + ".res", ResourceSaver.FLAG_COMPRESS) != OK:
				problem("Saving marble relief texture")
		quit(1 if failures else 0)
		return
	var src := args[0].trim_suffix("/") + "/"
	if args.has("--floating-rocks-only"):
		replace_floating_rocks(src)
		quit(1 if failures else 0)
		return
	if args.has("--court-lighting-only"):
		save_hdr_atlas(src, "court_radiance")
		save_hdr_atlas(src, "court_irradiance")
		quit(1 if failures else 0)
		return
	if args.has("--battle-plate-only") or args.has("--standalone-plate-only") or args.has("--painted-plate-only") or args.has("--cinema-plate-only") or args.has("--anime-plate-only"):
		var plate_name := "standalone_plate" if args.has("--standalone-plate-only") else "battle_plate"
		if args.has("--painted-plate-only"):
			plate_name = "battle_plate_painted"
		elif args.has("--cinema-plate-only"):
			plate_name = "battle_plate_cinema"
		elif args.has("--anime-plate-only"):
			plate_name = "battle_plate_anime"
		var plate := Image.load_from_file(src + plate_name + ".png")
		if plate == null or plate.is_empty():
			problem("Missing " + plate_name + ".png")
		else:
			var texture := ImageTexture.create_from_image(plate)
			if plate_name == "battle_plate_anime":
				texture.set_meta(&"cel_shaded", true)
			var plate_error := ResourceSaver.save(texture, DST + plate_name + ".res", ResourceSaver.FLAG_COMPRESS)
			if plate_error:
				problem("Saving %s: %d" % [plate_name, plate_error])
		quit(1 if failures else 0)
		return
	if FileAccess.file_exists(src + "court_irradiance.exr") or args.has("--floor-light-only"):
		save_hdr_atlas(src, "court_irradiance")
		if args.has("--floor-light-only") or failures > 0:
			quit(1 if failures else 0)
			return
	for id in ["firmament", "lithosphere", "court_radiance"]:
		var keep_atlas: bool = args.has("--geometry-only") or (args.has("--reuse-sky-atlases") and id != "court_radiance")
		keep_atlas = keep_atlas or (args.has("--reuse-firmament") and id == "firmament")
		if keep_atlas and ResourceLoader.exists(DST + id + ".res"):
			continue
		save_hdr_atlas(src, id)
		if failures > 0:
			quit(1)
			return
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	state.create_animations = false
	var err := doc.append_from_file(src + "Geometry.glb", state, 0)
	if err:
		problem("GLB decode %d" % err)
		quit(1)
		return
	var scene := doc.generate_scene(state)
	scene.name = "SanctumGeometry"
	var keys := {}
	var count := 0
	var arch_surfaces := 0
	var column_surfaces := 0
	for n in scene.find_children("*", "MeshInstance3D", true, false):
		var inst: MeshInstance3D = n
		count += 1
		var is_carved := is_architecture(inst)
		var neutral_column := is_column(inst)
		for surf in inst.mesh.get_surface_count():
			var source: Material = inst.mesh.surface_get_material(surf)
			var key := source.resource_name.trim_prefix("RT_")
			if is_carved and ARCH_SLOTS.has(key):
				if (inst.mesh.surface_get_format(surf) & Mesh.ARRAY_FORMAT_COLOR) == 0:
					problem("Missing baked cavity channel on " + str(inst.name))
					continue
				if neutral_column:
					key = COLUMN_SLOTS[key]
					column_surfaces += 1
				else:
					key = ARCH_SLOTS[key]
				arch_surfaces += 1
			var matpath := DST + "Materials/" + key + ".tres"
			if not ResourceLoader.exists(matpath):
				problem("Unknown material " + source.resource_name)
				continue
			var replacement: Material = load(matpath)
			if not replacement:
				problem("Failed loading " + matpath)
				continue
			inst.mesh.surface_set_material(surf, replacement)
			keys[key] = true
			if key.begins_with("Mirror") or key == "Grout" or inst.name.begins_with("Meridian pavement") or "healed hairline" in str(inst.name):
				inst.layers = 2
			if key in ["Sky", "Cloud", "BeamHaze", "GateHaze", "HaloViolet", "HaloRose", "HaloBlue", "Daybreak", "Stars", "Planet"] or inst.layers == 2:
				inst.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	if column_surfaces == 0:
		problem("No neutral column surfaces assigned")
	if arch_surfaces == 0:
		problem("No architectural marble surfaces assigned; check exported group and slot names")
	if failures == 0:
		var packed := PackedScene.new()
		err = packed.pack(scene)
		if not err: err = ResourceSaver.save(packed, DST + "SanctumGeometry.scn", ResourceSaver.FLAG_COMPRESS)
		if err: problem("Saving native geometry %d" % err)
	print("SANCTUM CONVERSION meshes=",count," materials=",keys.size()," marble_surfaces=",arch_surfaces," column_surfaces=",column_surfaces," failures=",failures)
	scene.free()
	quit(1 if failures else 0)

func replace_floating_rocks(src: String) -> void:
	var doc := GLTFDocument.new()
	var state := GLTFState.new()
	state.create_animations = false
	if doc.append_from_file(src + "Geometry.glb", state) != OK:
		problem("Could not read the floating rock meshes")
		return
	var incoming := doc.generate_scene(state)
	var geometry_path := DST + "SanctumGeometry.scn"
	var scene := (load(geometry_path) as PackedScene).instantiate()
	var material := load(DST + "Materials/FracturedRock.tres") as ShaderMaterial
	var replacements := 0
	for original in scene.find_children("*", "MeshInstance3D", true, false):
		var label := String(original.name)
		if not label.begins_with("RelicDebris") and not label.begins_with("DriftRaft"):
			continue
		var revised := incoming.find_child(label, true, false) as MeshInstance3D
		if revised == null or revised.mesh == null or material == null:
			problem("Missing replacement for " + label)
			continue
		original.mesh = revised.mesh
		for i in revised.mesh.get_surface_count():
			revised.mesh.surface_set_material(i, material)
		replacements += 1
	if replacements > 0 and failures == 0:
		var packed := PackedScene.new()
		if packed.pack(scene) != OK or ResourceSaver.save(packed, geometry_path, ResourceSaver.FLAG_COMPRESS) != OK:
			problem("Could not save the revised sanctum geometry")
	else:
		problem("Incomplete floating rock set")
	print("Replaced floating meshes: ", replacements)
	incoming.free()
	scene.free()
