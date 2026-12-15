extends SubViewportContainer
## The instrument is independent of gameplay time; hidden menus cost no 3D frames.

const BERYL := preload("res://Menu/VoyagePrism/Beryl.gdshader")
const PERIOD := 30.0
@onready var studio: SubViewport = $Studio
@onready var mount: Node3D = $Studio/Mount
@onready var mineral: Node3D = $Studio/Mount/Model/Mineral
@onready var meridian: Node3D = $Studio/Mount/Model/Meridian
@onready var caliper: Node3D = $Studio/Mount/Model/Caliper
@onready var splinters: Node3D = $Studio/Mount/Model/Splinters
var chips: Array[MeshInstance3D] = []
var rest: Array[Transform3D] = []
var elapsed := 0.0

func _ready() -> void:
    var cuts := {}
    for group: Node3D in [mineral, splinters]:
        for stone: MeshInstance3D in group.get_children():
            if not cuts.has(stone.mesh):
                cuts[stone.mesh] = _glass_for_cut(stone.mesh)
            stone.material_override = cuts[stone.mesh]
            if group == splinters:
                chips.append(stone)
                rest.append(stone.transform)
    visibility_changed.connect(_sync_visibility)
    _pose()
    _sync_visibility()

# Each authored crystal encloses its local origin. Derive the outward-facing
# planes once per mesh; coplanar triangles share a single plane.
func _glass_for_cut(mesh: Mesh) -> ShaderMaterial:
    var planes := PackedVector4Array()
    var faces := mesh.get_faces()
    for i in range(0, faces.size(), 3):
        var n := (faces[i+1]-faces[i]).cross(faces[i+2]-faces[i]).normalized()
        if n.is_zero_approx():
            continue
        if n.dot(faces[i]) < 0.0:
            n = -n
        var plane := Vector4(n.x, n.y, n.z, n.dot(faces[i]))
        var found := false
        for old in planes:
            if old.distance_squared_to(plane) < 0.000001:
                found = true
                break
        if not found:
            planes.append(plane)
    var count := planes.size()
    assert(count <= 24, "Glass cut exceeds the optical shader plane budget")
    planes.resize(24)
    var glass := ShaderMaterial.new()
    glass.shader = BERYL
    glass.set_shader_parameter("planes", planes)
    glass.set_shader_parameter("plane_count", mini(count, 24))
    return glass

func _sync_visibility() -> void:
    var active := is_visible_in_tree()
    studio.render_target_update_mode = SubViewport.UPDATE_WHEN_VISIBLE if active else SubViewport.UPDATE_DISABLED
    set_process(active)

func _process(delta: float) -> void:
    elapsed = fmod(elapsed + delta, PERIOD)
    _pose()

func _pose() -> void:
    var t := TAU * elapsed / PERIOD
    mount.position.y = 0.072 * sin(3.0*t)
    mineral.rotation = Vector3(0.05 * sin(2.0*t), 0.48*sin(t)-0.21, -0.07 + 0.025*cos(t))
    meridian.rotation = Vector3(0.08*sin(t), -t, 0.02*cos(t))
    caliper.rotation = Vector3(0.07*cos(t), 0.55*sin(t-0.2), 0.06*sin(t))
    for i in chips.size():
        var phase := float(i)*2.4
        var drift := Vector3(.065*cos(t+phase), .11*sin(2.*t+phase), .07*sin(t+phase))
        var turn := Basis(Vector3(.32, 1., .21).normalized(), (.46 if i%2==0 else -.55)*sin(t+phase))
        chips[i].transform = Transform3D(turn*rest[i].basis, rest[i].origin+drift)
