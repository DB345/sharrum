extends Control
# A small, isolated 3D stage. Rebuild only when the displayed state changes.
var root: Node3D
var camera: Camera3D
var last := []
var clock := 0.0
var focus := Vector3.ZERO
var radius := 10.0

func _ready():
    $Switch.toggled.connect(show_model)
    camera = Camera3D.new()
    camera.projection = Camera3D.PROJECTION_ORTHOGONAL
    $Model/Stage.add_child(camera)
    var sun := DirectionalLight3D.new()
    sun.rotation_degrees = Vector3(-48, -38, 0)
    sun.light_color = Color("ffe3bd")
    sun.shadow_enabled = true
    $Model/Stage.add_child(sun)
    camera.environment = Environment.new()
    camera.environment.background_mode = Environment.BG_COLOR
    camera.environment.background_color = Color("7895a3")
    camera.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    camera.environment.ambient_light_color = Color("adbfd4")
    camera.environment.ambient_light_energy = 0.65

func _process(delta):
    if not $Model.is_visible_in_tree() or not root: return
    clock += delta
    frame()

func frame():
    var angle := 0.52 + 0.09 * sin(clock * 0.28)
    camera.position = focus + radius * Vector3(sin(angle), 0.59, cos(angle))
    camera.look_at(focus)

func block(pos: Vector3, dims: Vector3, tint: Color, slope := 0.0) -> MeshInstance3D:
    var item := MeshInstance3D.new()
    var shape := BoxMesh.new()
    shape.size = dims
    var mat := StandardMaterial3D.new()
    mat.albedo_color = tint
    shape.material = mat
    item.mesh = shape
    item.position = pos
    item.rotation.z = slope
    root.add_child(item)
    return item

# Collect the skyline into one GPU instance batch per material.
var batches := {}

func building(pos: Vector3, dims: Vector3, tint: Color, slope := 0.0):
    if not batches.has(tint): batches[tint] = []
    var basis := Basis(Vector3.BACK, slope) * Basis.from_scale(dims)
    batches[tint].append(Transform3D(basis, pos))

func skyline():
    for tint in batches:
        var group := MultiMeshInstance3D.new()
        var batch := MultiMesh.new()
        batch.transform_format = MultiMesh.TRANSFORM_3D
        var cube := BoxMesh.new()
        var mat := StandardMaterial3D.new()
        mat.albedo_color = tint
        cube.material = mat
        batch.mesh = cube
        batch.instance_count = batches[tint].size()
        for i in range(batch.instance_count):
            batch.set_instance_transform(i, batches[tint][i])
        group.multimesh = batch
        root.add_child(group)
    batches.clear()

func show_model(enable: bool):
    $Model.visible = enable
    $Painting.visible = not enable
    $Switch.text = "Artwork" if enable else "3D view"

func illustrate(kind: String, level: int, fighting: bool, terrain: String, coastal: bool):
    var city := kind == "city"
    var sheet: Texture2D = preload("res://art/provinces.webp") if city else preload("res://art/forces.webp")
    var index := 1
    if city:
        if terrain == "Desert": index = 3
        elif coastal and level >= 4: index = 2
        elif level >= 3 or terrain == "Mountains": index = 0
    elif fighting: index = 2
    elif kind == "artillery": index = 3
    elif kind in ["armor","mechanized"]: index = 0
    var tile := AtlasTexture.new()
    tile.atlas = sheet
    var half := sheet.get_size() * 0.5
    tile.region = Rect2(Vector2(index % 2, index >> 1) * half, half).grow(-3)
    tile.filter_clip = true
    $Painting.texture = tile

func inspect(kind: String, location: int, level: int, accent: Color, fighting: bool, terrain := "", coastal := false):
    var key := [kind, location, level, accent, fighting, terrain, coastal]
    if key == last: return
    last = key
    illustrate(kind, level, fighting, terrain, coastal)
    if root: root.free()
    root = Node3D.new()
    $Model/Stage.add_child(root)
    var city := kind == "city"
    camera.size = 9.0 if city else 4.8
    focus = Vector3(0, 1 if city else 0.85, 0)
    frame()
    block(Vector3(0,-0.17,0), Vector3(60,0.3,60), Color("79634e" if fighting else "657450"))
    var rng := RandomNumberGenerator.new()
    rng.seed = location
    if terrain == "Desert":
        block(Vector3(0,-0.06,0),Vector3(60,0.1,60),Color("bf9965"))
    if city:
        for x in range(-7,8):
            building(Vector3(x*1.55,0,2.12),Vector3(1.55,0.15,0.2),Color("bea888"))
        for x in [-0.54,0.54]:
            building(Vector3(x,0.24,1),Vector3(0.09,0.17,2.4),Color("bea888"))
        block(Vector3(0,0,1), Vector3(42,0.03,2), Color("276378"))
        block(Vector3(0,0.09,0), Vector3(1.25,0.16,40), Color("b0a38d"))
        for x in range(-8,9):
            if x == 0: continue
            for z in range(-7,6):
                if z in [0,1]: continue
                if rng.randi_range(0,9) > level + 3: continue
                var h := rng.randf_range(0.48, 1.15 + level * 0.33)
                var p := Vector3(x*1.55,0,z*1.8+0.1)
                var wall := Color("d9be98") if h < 2 else Color("547184")
                building(p+Vector3.UP*h/2,Vector3(1.08,h,1.3),wall)
                if h < 2:
                    for side in [-1,1]:
                        building(p+Vector3(side*0.29,h+0.13,0),Vector3(0.69,0.09,1.42),Color("a44e34"),-side*0.47)
                else:
                    building(p+Vector3.UP*h,Vector3(1.14,0.12,1.36),accent)
                for floor_id in range(1,int(h/0.48)+1):
                    building(p+Vector3(0,floor_id*0.45,0.655),Vector3(0.85,0.16,0.04),Color("223844"))
        skyline()
        return
    block(Vector3(0,0,0),Vector3(45,0.05,3.5),Color("514f49"))
    var paint := Color("68704d").darkened((3-level)*0.1)
    if kind in ["armor","mechanized","artillery"]:
        for side in [-1,1]:
            block(Vector3(0,0.39,side*0.82),Vector3(3.7,0.64,0.44),Color("25292a"))
            for j in range(6):
                var wheel := block(Vector3(-1.45+j*0.58,0.36,side*1.05),Vector3.ONE,paint)
                var cyl := CylinderMesh.new()
                cyl.top_radius = 0.255
                cyl.bottom_radius = 0.255
                cyl.height = 0.11
                cyl.material = wheel.mesh.material
                wheel.mesh = cyl
                wheel.rotation.x = PI/2
        block(Vector3(0,0.92,0),Vector3(3.95,0.52,2.2),paint)
        block(Vector3(-0.22,1.45,0),Vector3(1.95,0.6,1.5),paint.lightened(0.08))
        block(Vector3(0,1.46,0),Vector3(0.22,0.61,1.52),accent)
        for j in range(6):
            block(Vector3(-1.6+j*0.35,1.21,0.9),Vector3(0.28,0.1,0.28),paint.darkened(0.18))
        block(Vector3(-0.55,1.82,0),Vector3(0.62,0.12,0.58),paint)
        block(Vector3(0.34,1.83,0.47),Vector3(0.26,0.18,0.17),Color("172831"))
        if kind == "artillery":
            block(Vector3(2.05,2.08,0),Vector3(3.25,0.19,0.2),paint,0.43)
        elif kind == "mechanized":
            block(Vector3(1.28,1.49,0),Vector3(1.1,0.09,0.1),paint)
            block(Vector3(-1.37,1.37,0),Vector3(1.14,0.56,2.05),paint)
        else:
            block(Vector3(1.95,1.49,0),Vector3(2.5,0.14,0.15),paint,0.07)
        block(Vector3(-0.8,2.11,-0.5),Vector3(0.035,1.13,0.035),Color("232726"))
    for i in range(4):
        var p := Vector3(-2.6+i*0.84,0,1.9+i%2*0.43)
        for side in [-1,1]:
            block(p+Vector3(side*0.1,0.25,0),Vector3(0.16,0.5,0.18),Color("343d34"))
        block(p+Vector3.UP*0.73,Vector3(0.46,0.54,0.32),paint)
        block(p+Vector3.UP*1.12,Vector3(0.25,0.27,0.26),Color("a78066"))
        block(p+Vector3.UP*1.24,Vector3(0.34,0.15,0.33),paint)
        block(p+Vector3(0.13,0.79,0.21),Vector3(0.78,0.09,0.1),Color("202423"),-0.32)
    if fighting:
        for i in range(10):
            block(Vector3(i-5,0.22,2.95),Vector3(0.95,0.44,0.5),Color("998466"))
