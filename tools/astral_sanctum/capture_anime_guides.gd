extends SceneTree
## Export the stage-camera normals and depth for offline ink and aerial perspective.
const DIR := "res://asset/Environment/AstralSanctum/Realtime/"

func _initialize() -> void:
	call_deferred("capture")

func capture() -> void:
	var output := OS.get_cmdline_user_args()[0]
	DirAccess.make_dir_recursive_absolute(output)
	var battle := (load("res://battle/Battle.tscn") as PackedScene).instantiate()
	var stage := battle.get_node("bg/SanctumViewport") as SubViewport
	var court := stage.get_node("AstralSanctum")
	var plate := load(DIR + "battle_plate_cinema.res") as Texture2D
	if plate.get_size() != Vector2(stage.size) or plate.get_image().save_png(output.path_join("battle_plate_cinema.png")) != OK:
		push_error("Missing or mismatched cinema plate")
		battle.free()
		quit(1)
		return
	var view := SubViewport.new()
	view.size = stage.size * 2
	view.own_world_3d = true
	view.render_target_update_mode = SubViewport.UPDATE_ONCE
	var camera := stage.get_node("StageCamera").duplicate() as Camera3D
	camera.environment = Environment.new()
	camera.environment.background_mode = Environment.BG_COLOR
	camera.environment.background_color = Color(0, 0, 1)
	view.add_child(camera)
	var guide := ShaderMaterial.new()
	guide.shader = Shader.new()
	guide.shader.code = """
		shader_type spatial;
		render_mode unshaded, cull_disabled, fog_disabled;
		void fragment() {
			ALBEDO = vec3(NORMAL.xy * 0.5 + 0.5, clamp(-VERTEX.z / 128.0, 0.0, 1.0));
		}
	"""
	# Exclude the sky dome, transparent fog cards and all moving objects.
	var model := court.get_node("Model").duplicate() as Node3D
	view.add_child(model)
	for child in model.find_children("*", "MeshInstance3D", true, false):
		var mesh := child as MeshInstance3D
		if mesh.get_parent().name == &"Court" or court.is_static_masonry(mesh):
			mesh.material_override = guide
		else:
			mesh.hide()
	var city := court.get_node("ChoirCity").duplicate() as MeshInstance3D
	city.material_override = guide
	view.add_child(city)
	battle.free()
	root.add_child(view)
	await RenderingServer.frame_post_draw
	var image := view.get_texture().get_image()
	var err := image.save_png(output.path_join("anime_geometry.png"))
	print("ANIME_GUIDE ", image.get_size(), " ", error_string(err))
	view.queue_free()
	await process_frame
	quit(err)
