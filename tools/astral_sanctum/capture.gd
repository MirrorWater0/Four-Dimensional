extends SceneTree
func _initialize() -> void:
	call_deferred("capture")
func capture() -> void:
	root.mode = Window.MODE_WINDOWED
	root.content_scale_mode = Window.CONTENT_SCALE_MODE_DISABLED
	root.size = Vector2i(1560, 1000)
	root.msaa_2d = Viewport.MSAA_DISABLED
	root.msaa_3d = Viewport.MSAA_4X
	root.scaling_3d_mode = Viewport.SCALING_3D_MODE_BILINEAR
	root.scaling_3d_scale = 1.25
	var err := change_scene_to_file("res://asset/Environment/AstralSanctum/AstralSanctum.tscn")
	if err: quit(err); return
	if root.has_node("MouseTrail"): root.get_node("MouseTrail").hide()
	for i in range(22):
		await process_frame
		await RenderingServer.frame_post_draw
	var image := root.get_texture().get_image()
	if image == null or image.is_empty(): quit(2); return
	var output := OS.get_cmdline_user_args()[0]
	err = image.save_png(output)
	print("SANCTUM_RENDER scene=",current_scene.name," renderer=",RenderingServer.get_current_rendering_method()," GPU=",RenderingServer.get_video_adapter_name()," size=",image.get_size()," floor_materials=",current_scene.local_floors.size()," reflection=",current_scene.mirror.size," save=",error_string(err))
	quit(err)
