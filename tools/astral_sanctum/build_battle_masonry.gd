extends SceneTree
## Offline: keep the exact court depth without uploading separate UV, normal and material streams.
const COURT := preload("res://asset/Environment/AstralSanctum/Realtime/PlanarCourt.gd")
const DIR := "res://asset/Environment/AstralSanctum/Realtime/"

func _initialize() -> void:
	var model := (load(DIR + "SanctumGeometry.scn") as PackedScene).instantiate() as Node3D
	var batch := SurfaceTool.new()
	batch.begin(Mesh.PRIMITIVE_TRIANGLES)
	var surfaces := 0
	var triangles := 0
	for child in model.find_children("*", "MeshInstance3D", true, false):
		var part := child as MeshInstance3D
		if not COURT.is_static_masonry(part):
			continue
		var transform := part.transform
		var parent := part.get_parent_node_3d()
		while parent != null:
			transform = parent.transform * transform
			parent = parent.get_parent_node_3d()
		var mesh := part.mesh as ArrayMesh
		for i in mesh.get_surface_count():
			if mesh.surface_get_primitive_type(i) != Mesh.PRIMITIVE_TRIANGLES:
				push_error("Unexpected primitive in " + str(part.name))
				model.free()
				quit(1)
				return
			var arrays := mesh.surface_get_arrays(i)
			var vertices: PackedVector3Array = transform * arrays[Mesh.ARRAY_VERTEX]
			var indices = arrays[Mesh.ARRAY_INDEX]
			if indices == null:
				for p in vertices:
					batch.add_vertex(p)
				triangles += vertices.size() / 3
			else:
				for idx in indices:
					batch.add_vertex(vertices[idx])
				triangles += indices.size() / 3
			surfaces += 1
	model.free()
	batch.index()
	var shell := batch.commit()
	if surfaces == 0 or shell.get_surface_count() != 1 or shell.surface_get_array_index_len(0) != triangles*3:
		push_error("Incomplete masonry batch")
		quit(1)
		return
	print("Battle masonry: ", surfaces, " surfaces -> 1, ", triangles, " triangles")
	quit(ResourceSaver.save(shell, DIR + "BattleMasonry.res", ResourceSaver.FLAG_COMPRESS))
