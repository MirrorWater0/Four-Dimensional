extends SceneTree
## Offline modelling tool. Run with godot --headless --path . --script tools/astral_sanctum/build_celestial_city.gd
const OUTPUT := "res://asset/Environment/AstralSanctum/Realtime/"
const ASH := Color("#828799")
const SHALE := Color("#515871")
const ROOF := Color("#454963")
const BRONZE := Color("#b99362")
const GOLD := Color("#edc289")
const RECESS := Color("#353a54")
const LAMP := Color("#ffd899")
const OPAL := Color("#9fdcff")
var faces := SurfaceTool.new()

func _initialize() -> void:
	var args := OS.get_cmdline_user_args()
	if args.size() == 2 and args[0] == "--export-city":
		var instance := MeshInstance3D.new()
		instance.name = "ChoirCity"
		instance.mesh = load(OUTPUT + "ChoirCity.res")
		var doc := GLTFDocument.new()
		var state := GLTFState.new()
		var result := doc.append_from_scene(instance, state)
		if result == OK:
			result = doc.write_to_filesystem(state, args[1])
		instance.free()
		quit(result)
		return
	faces.begin(Mesh.PRIMITIVE_TRIANGLES)
	for side in [-1, 1]:
		wing(side)
	reliquary()
	var err := save_mesh("ChoirCity")
	if err == OK:
		faces.begin(Mesh.PRIMITIVE_TRIANGLES)
		armillary()
		err = save_mesh("EclipseDial")
	quit(err)

func save_mesh(label: String) -> Error:
	faces.index()
	var mesh := faces.commit()
	mesh.resource_name = label
	print(label, " triangles: ", mesh.surface_get_array_index_len(0) / 3)
	return ResourceSaver.save(mesh, OUTPUT + label + ".res", ResourceSaver.FLAG_COMPRESS)

func quad(a: Vector3, b: Vector3, c: Vector3, d: Vector3, tint: Color) -> void:
	var normal := (b - a).cross(c - a).normalized()
	# Describe outward faces counter-clockwise, then submit Godot's clockwise triangles.
	for point: Vector3 in [a, c, b, a, d, c]:
		faces.set_normal(normal)
		faces.set_color(tint)
		faces.add_vertex(point)

func course(base: Vector3, y0: float, r0: float, y1: float, r1: float, tint: Color, sides := 8) -> void:
	for i in sides:
		var a := TAU * (i + 0.5) / sides
		var b := a + TAU / sides
		var u := Vector3(cos(a), 0, sin(a))
		var v := Vector3(cos(b), 0, sin(b))
		quad(base + u*r0 + Vector3.UP*y0, base + u*r1 + Vector3.UP*y1,
			base + v*r1 + Vector3.UP*y1, base + v*r0 + Vector3.UP*y0, tint)

func tower(base: Vector3, height: float, radius: float, lantern: bool) -> void:
	var shoulder := height * 0.54
	var eaves := height * 0.69
	course(base, -2.0, radius*1.16, shoulder, radius*0.90, ASH)
	course(base, shoulder-0.7, radius*0.9, shoulder, radius*1.11, SHALE)
	course(base, shoulder, radius*1.11, shoulder+0.4, radius, BRONZE)
	course(base, shoulder+0.4, radius, eaves, radius, ASH)
	# Pointed openings sit inside the flat face of each belfry.
	for i in 8:
		var a := TAU * i / 8
		var wall := Vector3(cos(a), 0, sin(a))
		var tangent := Vector3(-sin(a), 0, cos(a))
		var sill := base + wall * (radius*cos(PI/8)+0.035) + Vector3.UP * (shoulder+0.65)
		var span := tangent * radius * 0.12
		var up := Vector3.UP * (eaves-shoulder-1.1)
		for opening: int in [-1, 1]:
			var foot := sill + span * 1.32 * opening
			quad(foot-span, foot+up*0.76-span, foot+up, foot, RECESS)
			quad(foot, foot+up, foot+up*0.76+span, foot+span, RECESS)
			if lantern and (i + opening) % 3 == 0:
				foot += wall * 0.035
				quad(foot-span*0.62, foot+up*0.44-span*0.62, foot+up*0.56, foot+span*0.62, LAMP)
		# Slit windows and stringcourses give the broad drum a readable storey height.
		for level in 4:
			var y := 0.6 + shoulder * (0.12 + level * 0.22)
			var drum_radius := lerpf(radius*1.16, radius*0.90, (y+2.0)/(shoulder+2.0))
			var ledge := base + wall * (drum_radius*cos(PI/8)+0.055) + Vector3.UP*y
			var rise := Vector3.UP * height * 0.046
			quad(ledge-span*0.52, ledge+rise-span*0.44, ledge+rise*1.18, ledge+span*0.52, RECESS)
	for level in [0.26, 0.48]:
		var y: float = height * level
		var drum_radius := lerpf(radius*1.16, radius*0.90, (y+2.0)/(shoulder+2.0))
		course(base, y-0.22, drum_radius, y, drum_radius+0.14, SHALE)
		course(base, y, drum_radius+0.14, y+0.12, drum_radius, ASH)
	course(base, eaves-0.5, radius, eaves, radius*1.20, SHALE)
	course(base, eaves, radius*1.20, eaves+0.28, radius*1.19, GOLD)
	course(base, eaves+0.28, radius*1.19, eaves+height*0.10, radius*0.58, ROOF)
	course(base, eaves+height*0.10, radius*0.58, height-1.8, radius*0.16, ROOF)
	course(base, height-1.8, radius*0.16, height+0.8, 0.025, BRONZE)
	if lantern:
		# Four pinnacles break up each main roof's silhouette against the sky.
		for i in 4:
			var a := TAU * (i + 0.5) / 4
			var turret := base + Vector3(cos(a), 0, sin(a)) * radius * 1.05
			course(turret, eaves-1.1, radius*0.17, eaves+0.8, radius*0.14, ASH)
			course(turret, eaves+0.8, radius*0.21, height*0.87, 0.03, BRONZE)
		course(base, height-2.0, radius*0.22, height-1.7, radius*0.23, GOLD)

func arcade(start: Vector3, end: Vector3, deck: float, bays: int) -> void:
	var along := (end-start).normalized()
	var front := Vector3(-along.z, 0, along.x)
	var width := start.distance_to(end) / bays
	var depth := front * 0.81
	for i in bays:
		var foot := start + along * (width*i)
		for j in 12:
			var x0 := j / 12.0
			var x1 := (j+1) / 12.0
			var a := foot + along*width*x0 + Vector3.UP * (deck - 4.6 + 3.2*sin(PI*x0))
			var b := foot + along*width*x1 + Vector3.UP * (deck - 4.6 + 3.2*sin(PI*x1))
			var top_a := foot + along*width*x0 + Vector3.UP*deck
			var top_b := foot + along*width*x1 + Vector3.UP*deck
			quad(a+depth, b+depth, top_b+depth, top_a+depth, ASH)
			quad(b-depth, a-depth, top_a-depth, top_b-depth, ASH)
			quad(a-depth, b-depth, b+depth, a+depth, SHALE)
			quad(top_a+depth, top_b+depth, top_b-depth, top_a-depth, BRONZE)
		course(foot, -1.0, 0.87, deck-4.1, 0.74, SHALE)
		course(foot, deck-4.5, 0.74, deck-4.0, 1.02, ASH)

func wing(side: int) -> void:
	# Unequal roof lines across the two wings leave the altar's central sight line open.
	var offset := 2.0 if side == 1 else 0.0
	for station: Vector3 in [Vector3(14, 10,-81), Vector3(34, 20,-84), Vector3(53,14,-89), Vector3(66,26,-81)]:
		tower(Vector3(side*station.x, 0, station.z-7), station.y+offset, 2.35, false)
	var points := [Vector3(side*10,0,-74), Vector3(side*(25+offset),0,-64),
		Vector3(side*(48-offset),0,-68), Vector3(side*68,0,-60)]
	for i in range(points.size()-1):
		var a: Vector3 = points[i]
		var b: Vector3 = points[i+1]
		arcade(a if side > 0 else b, b if side > 0 else a, 8.3, 4)
	for i in points.size():
		var base: Vector3 = points[i]
		var height: float = [11.5, 17.5+offset, 23.2-offset*1.6, 18.5][i]
		var radius: float = [1.05, 1.74, 2.24, 1.65][i]
		tower(base, height, radius, true)
		if i in [1, 2]:
			for k in 4:
				var angle := TAU * (k+0.5) / 4
				var buttress := Vector3(cos(angle), 0, sin(angle)) * radius * 1.32
				tower(base + buttress, height * (0.63 if k % 2 == 0 else 0.74), radius*0.38, false)

# Share the city mesh so Cycles, Godot depth and reflections agree.
func reliquary() -> void:
	var deck := Vector3(0, 6.78, -30.8)
	var port := deck + Vector3.UP * 2.61
	# Broken meridian behind the aperture, open at the zenith for the beam.
	var axis := port + Vector3.FORWARD * 0.55
	var front := axis + Vector3.BACK * 0.18
	for i in 36:
		if i in [8, 9, 25, 26, 27, 28]:
			continue
		var a := TAU * i / 36
		var b := TAU * (i+1) / 36
		var u := Vector3(cos(a), sin(a), 0)
		var v := Vector3(cos(b), sin(b), 0)
		quad(front+u*2.74, front+u*2.94, front+v*2.94, front+v*2.74, BRONZE)
		quad(front+u*2.94, axis+u*2.94, axis+v*2.94, front+v*2.94, SHALE)
		quad(front+u*3.19, front+u*3.24, front+v*3.24, front+v*3.19, GOLD)
		var ray := (u+v).normalized()
		var tangent := (v-u).normalized()
		var length := 3.96 if i % 3 == 1 else 3.28
		var seat := front + Vector3.BACK * 0.035
		quad(seat+ray*2.50, seat+ray*2.87-tangent*0.135, seat+ray*length,
			seat+ray*2.87+tangent*0.135, OPAL if i % 3 == 1 else GOLD)
	# Stepped bronze and stone undercroft, with a cut crystal in the central socket.
	course(deck, -1.32, 2.38, -0.61, 4.66, SHALE, 48)
	course(deck, -0.84, 4.23, -0.66, 4.66, GOLD, 48)
	course(deck, -1.43, 2.33, -1.24, 2.71, BRONZE, 48)
	course(deck, -1.68, 1.14, -1.42, 2.36, RECESS, 48)
	course(deck, -1.81, 1.15, -1.67, 1.19, GOLD, 32)
	pendant(deck + Vector3.DOWN*1.80, 0.68, 1.95)
	for i in 12:
		var a := TAU*i/12
		var radial := Vector3(cos(a), 0, sin(a))
		var side := Vector3(-sin(a), 0, cos(a)) * 0.18
		var foot := deck + radial*2.32 + Vector3.DOWN*1.43
		var shoulder := deck + radial*4.78 + Vector3.DOWN*0.54
		var ridge := deck + radial*3.86 + Vector3.DOWN*1.25
		quad(foot-side, ridge-side, ridge+side, foot+side, BRONZE)
		quad(ridge-side, shoulder-side, shoulder+side, ridge+side, GOLD)
		var socket := deck + radial*5.45
		course(socket, -0.89, 0.23, -0.34, 0.40, BRONZE)
		course(socket, -0.94, 0.27, -0.81, 0.31, GOLD)
		pendant(socket + Vector3.DOWN*0.93, 0.15, 0.66 if i % 2 else 1.02)

func pendant(base: Vector3, radius: float, length: float) -> void:
	course(base, -length*0.26, radius, 0, radius*0.75, OPAL, 6)
	course(base, -length, 0.012, -length*0.26, radius, OPAL, 6)

func dial_point(angle: float, radius: float, depth: float) -> Vector3:
	return Vector3(cos(angle)*radius, depth, sin(angle)*radius)

func dial_sector(a: float, b: float, inner: float, outer: float, depth: float, tint: Color) -> void:
	var p := dial_point(a,inner,depth)
	var q := dial_point(b,inner,depth)
	var r := dial_point(b,outer,depth)
	var s := dial_point(a,outer,depth)
	var back := Vector3.DOWN * (2.0*depth)
	quad(p,q,r,s,tint)
	quad(s+back,r+back,q+back,p+back,tint)
	quad(s,r,r+back,s+back,tint.darkened(0.16))
	quad(q,p,p+back,q+back,tint.darkened(0.12))
	quad(p,s,s+back,p+back,tint)
	quad(r,q,q+back,r+back,tint)

func armillary() -> void:
	for i in 144:
		var a := TAU * i / 144
		var b := TAU * (i+1) / 144
		dial_sector(a,b,14.50,14.66,0.12,BRONZE)
		dial_sector(a,b,15.20,15.30,0.085,GOLD)
		if i % 3 == 0:
			var length := 15.82 if i % 12 == 0 else 15.22
			dial_sector(a+0.011,b-0.011,14.58,length,0.16,BRONZE)
		if i % 12 == 0:
			dial_sector(a,b,14.0,14.53,0.09,GOLD)

