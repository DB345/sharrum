extends Control
# A small, isolated 3D stage. Rebuild only when the displayed state changes.
var map_piece := false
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
    # Low cool edge light separates kit from the ground and the far side of a turret.
    var rim := DirectionalLight3D.new()
    rim.rotation_degrees = Vector3(-21,156,0)
    rim.light_color = Color("acd7ff")
    rim.light_energy = 0.67
    rim.light_specular = 0.48
    $Model/Stage.add_child(rim)
    camera.environment = Environment.new()
    camera.environment.background_mode = Environment.BG_COLOR
    camera.environment.background_color = Color("7895a3")
    camera.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
    camera.environment.ambient_light_color = Color("adbfd4")
    camera.environment.ambient_light_energy = 0.65

func _process(delta):
    if map_piece: return
    if not $Model.is_visible_in_tree() or not root: return
    clock += delta
    frame()

var facing := 0

func face_line(attacking: bool):
    facing = 1 if attacking else -1

func frame():
    var angle := 0.52 + 0.09 * sin(clock * 0.28)
    if facing != 0: angle = -facing * angle
    camera.position = focus + radius * Vector3(sin(angle), 0.49 if camera.size > 5 else 0.32, cos(angle))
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
    if not map_piece: illustrate(kind, level, fighting, terrain, coastal)
    joints.clear()
    turning_shell=null
    if root: root.free()
    root = Node3D.new()
    $Model/Stage.add_child(root)
    if map_piece and (kind.begins_with("air/") or kind.begins_with("sea/")):
        if kind.begins_with("air/"): aircraft(kind.trim_prefix("air/"))
        else: ship(kind.trim_prefix("sea/"))
        assemble()
        return
    var city := kind == "city"
    camera.size = 9.0 if city else 4.8
    focus = Vector3(0, 1 if city else 0.85, 0)
    frame()
    if not map_piece: block(Vector3(0,-0.17,0), Vector3(60,0.3,60), Color("776a59" if fighting else "596353"))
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
    if not opened and not map_piece:
        opened = true
        $Switch.button_pressed = true
    var mounted := kind in ["armor","artillery","air_defense","mechanized"]
    camera.size = 4.25 if mounted else 2.24
    focus = Vector3(0.18,0.98,0.24) if mounted else Vector3(0,0.88,0)
    frame()
    var paint := Color("838662").darkened(clampf((3-level)*0.07,0,0.24))
    if kind == "special_forces": paint = Color("47565c")
    if facing != 0:
        paint = paint.lerp(accent,0.22)
        if mounted and facing < 0: root.scale.x = -1.0
    var earth := Color("917a5d") if fighting else Color("6d7157")
    if not map_piece: part(0,Vector3.ZERO,Vector3(24,0.055,5.5),earth)
    for j in range(0 if map_piece else 120):
        var spot := Vector3(rng.randf_range(-5,5),0.027,rng.randf_range(-2.7,2.7))
        part(1,spot,Vector3(rng.randf_range(0.04,0.38),0.011,0.08),earth.darkened(rng.randf_range(0.05,0.32)))
    if not map_piece:
        # Keep the foreground clear. Earth, stone and dry grass are instanced with the unit.
        for i in range(82):
            var edge := Vector3(rng.randf_range(-6.3,6.3),0,rng.randf_range(-4.8,-2.1))
            var stone := earth.lerp(Color("4b5149"),rng.randf_range(0.15,0.9))
            part(1,edge,Vector3(rng.randf_range(0.75,2.9),rng.randf_range(0.45,1.65),1.36),stone,rng.randf_range(-0.32,0.32))
        for i in range(67):
            var grass := Vector3(rng.randf_range(-5.6,5.6),0.08,rng.randf_range(-2.1,2.4))
            if abs(grass.x)<1.8 and abs(grass.z)<1.05: continue
            var straw := Color("b8a16a") if fighting else Color("a6a269")
            for j in range(3):
                part(3,grass+Vector3(0.055*j,0,0),Vector3(0.042,rng.randf_range(0.14,0.49),0.058),straw.darkened(rng.randf_range(0.0,0.36)),0.6-j*0.47)
    if mounted:
        vehicle(kind,paint,accent)
    else:
        trooper(Vector3(0,0.03,0),paint,accent,0,fighting or kind=="special_forces")
    if fighting and not map_piece:
        for j in range(14):
            part(1,Vector3(j*0.78-5,0.16,-1.82),Vector3(0.94,0.37,0.65),Color("988265"))
    assemble()

var opened := false
var groups := {}
var joint := ""
var pivot := Vector3.ZERO
var joints := []

# Animation changes only instance transforms. Each shared pose has its own stage.
func motion(t: float, firing: bool):
    var slew := Basis(Vector3.UP,sin(t*1.4)*(0.24 if firing else 0.09))
    var recoil := Vector3.LEFT*0.11*maxf(0.0,1.0-fmod(t,1.6)/0.21) if firing else Vector3.ZERO
    if turning_shell:
        turning_shell.transform=Transform3D(slew,turn_origin+slew*(recoil-turn_origin))
    for j in joints:
        var mesh: MultiMesh = j[0]
        var rest: Transform3D = j[2]
        var anchor: Vector3 = j[4]
        var basis := Basis.IDENTITY
        if j[3]=="stride":
            if firing: continue
            var step := sin(t*7.0)*signf(anchor.x)
            basis = Basis(Vector3.RIGHT,-0.28*step+signf(anchor.x)*0.16)
            rest.origin.y += 0.08*maxf(0.0,cos(t*7.0)*signf(anchor.x))
        elif j[3]=="turret":
            basis = slew
            rest.origin += recoil
        elif firing: continue
        elif j[3]=="wheel": basis = Basis(Vector3.BACK,-t*4.0)
        elif j[3]=="track": rest.origin.x -= fmod(t*0.88,0.15)
        rest.origin = anchor+basis*(rest.origin-anchor)
        rest.basis = basis*rest.basis
        mesh.set_instance_transform(j[1],rest)

const STEEL := Color("272d30")
const RUBBER := Color("181d20")
const GLASS := Color("254459")

# Shared unit meshes, one draw per shape. Per-instance colour carries paint and insignia.
func part(shape: int, p: Vector3, size3: Vector3, tint: Color, roll := 0.0, pitch := 0.0):
    # Keep rubbed metal, tyres and optics free of the cloth camouflage layer.
    if tint in [STEEL,RUBBER,GLASS]: shape+=4
    if not groups.has(shape): groups[shape] = []
    var basis := Basis(Vector3.BACK,roll)*Basis(Vector3.RIGHT,pitch)*Basis.from_scale(size3)
    groups[shape].append([Transform3D(basis,p),tint,joint,pivot])

# Shared triplanar field pattern keeps camouflage continuous across equipment panels.
static var fabric: Texture2D

func pattern() -> Texture2D:
    if fabric != null: return fabric
    var noise := FastNoiseLite.new()
    noise.seed = 531
    noise.frequency = 0.071
    var image := Image.create(96,96,false,Image.FORMAT_RGB8)
    for y in range(96):
        for x in range(96):
            var value := noise.get_noise_2d(x,y)
            var ink := Color("7f846f") if value < -0.24 else (Color("b59e81") if value < -0.09 else (Color("e6e7ce") if value < 0.19 else Color("fffae9")))
            image.set_pixel(x,y,ink)
    image.generate_mipmaps()
    fabric = ImageTexture.create_from_image(image)
    return fabric

func assemble():
    finish_shell()
    for batch_key in groups:
        var shape := int(batch_key)%4
        var mesh: PrimitiveMesh
        if shape == 0: mesh = BoxMesh.new()
        elif shape == 1:
            var sphere := SphereMesh.new()
            sphere.radius = 0.5
            sphere.height = 1
            sphere.radial_segments = 12
            sphere.rings = 6
            mesh = sphere
        else:
            var cylinder := CylinderMesh.new()
            cylinder.height = 1
            cylinder.radial_segments = 8 if shape == 3 else 18
            cylinder.bottom_radius = 0.5
            cylinder.top_radius = 0.36 if shape == 3 else 0.5
            mesh = cylinder
        var mat := StandardMaterial3D.new()
        mat.vertex_color_use_as_albedo = true
        mat.vertex_color_is_srgb = true
        mat.roughness = 0.38 if batch_key>=4 else 0.78
        mat.metallic = 0.19 if shape >= 2 else 0.03
        if batch_key<4 and not (str(last[0]).begins_with("air/") or str(last[0]).begins_with("sea/")):
            mat.albedo_texture = pattern()
            mat.uv1_triplanar = true
            mat.uv1_world_triplanar = true
            mat.uv1_scale = Vector3.ONE * 0.52
        mesh.material = mat
        var mm := MultiMesh.new()
        mm.transform_format = MultiMesh.TRANSFORM_3D
        mm.use_colors = true
        mm.mesh = mesh
        mm.instance_count = groups[batch_key].size()
        for j in range(mm.instance_count):
            mm.set_instance_transform(j,groups[batch_key][j][0])
            mm.set_instance_color(j,groups[batch_key][j][1])
            var entry: Array = groups[batch_key][j]
            if map_piece and entry.size()>2 and entry[2]!="":
                joints.append([mm,j,entry[0],entry[2],entry[3]])
        var batch := MultiMeshInstance3D.new()
        batch.multimesh = mm
        root.add_child(batch)
    groups.clear()
    joint = ""

func vehicle(kind: String, paint: Color, accent: Color):
    var wheels := kind in ["mechanized","air_defense"]
    var shade := paint.darkened(0.32)
    # Undercut hull and angled nose leave the tracks visible at both ends.
    var chassis := PackedVector2Array([Vector2(-1.96,-.774),Vector2(-1.72,-.899),
        Vector2(1.6,-.899),Vector2(2.115,-.631),Vector2(2.115,.631),
        Vector2(1.6,.899),Vector2(-1.72,.899),Vector2(-1.96,.774)])
    skin(chassis,.812,.52,.854,shade)
    plate(chassis,1.145,.34,paint,.917,Vector2(-.143,0))
    for i in range(7):
        part(0,Vector3(1.85,.959,-.612+i*.204),Vector3(.282,.035,.046),shade,-.628)
    for side in [-1,1]:
        if not wheels:
            part(0,Vector3(0,0.39,side*0.88),Vector3(3.27,0.574,0.39),RUBBER)
            for end in [-1,1]:
                var drive:=Vector3(1.764*end,.501,.936*side)
                part(2,drive,Vector3(.433,.41,.433),RUBBER,0,PI/2)
                part(2,drive,Vector3(.307,.443,.307),STEEL,0,PI/2)
                part(2,drive,Vector3(.185,.456,.185),shade,0,PI/2)
                part(0,Vector3(1.792*end,.189,.938*side),Vector3(.415,.102,.448),STEEL,.751*end)
            for j in range(24):
                joint = "track"
                part(0,Vector3(-1.72+j*0.15,0.086,side*0.9),Vector3(0.121,0.1,0.46),STEEL)
        joint = ""
        var count := 4 if wheels else 7
        var d := 0.8 if wheels else 0.52
        for j in range(count):
            var hub := Vector3(-1.56+j*3.12/(count-1),0.04+d/2,side*0.97)
            part(2,hub,Vector3(d,0.38,d),RUBBER,0,PI/2)
            part(2,hub,Vector3(d*0.75,0.401,d*0.75),shade,0,PI/2)
            for spoke in range(5):
                var ang := TAU*spoke/5
                joint = "wheel"
                pivot = hub
                part(0,hub+Vector3(cos(ang)*d*0.238,sin(ang)*d*0.238,side*0.207),Vector3(0.035,0.035,0.019),STEEL)
                joint = ""
            part(2,hub,Vector3(d*0.31,0.43,d*0.31),paint,0,PI/2)
        for j in range(8):
            part(0,Vector3(-1.69+j*0.47,0.91,side*1.05),Vector3(0.45,0.26 if wheels else 0.43,0.15),[shade,paint,paint.lightened(0.1),paint][j%4])
        part(0,Vector3(1.93,0.93,side*0.77),Vector3(0.11,0.095,0.22),Color("ffdfa0"))
        # Recessed running gear, spaced skirt hinges, and towing eyes on the glacis.
        part(0,Vector3(-0.09,1.119,side*1.059),Vector3(3.88,0.055,0.141),shade)
        for j in range(8):
            var cut := Vector3(-1.69+j*0.47,1.04,side*1.132)
            part(0,cut,Vector3(0.18,0.048,0.032),STEEL)
        part(2,Vector3(1.99,0.67,side*0.54),Vector3(0.157,0.136,0.157),shade,PI/2)
        part(0,Vector3(1.636,1.045,side*.544),Vector3(.459,.084,.39),shade,-.349)
    # Engine louvres, fender boxes, tow loops and lamps.
    part(0,Vector3(-1.498,1.156,0),Vector3(.866,.074,1.743),shade)
    for side in [-1,1]:
        for i in range(4):
            part(0,Vector3(-1.512+i*.846,1.103,side*.951),Vector3(.79,.099,.257),paint)
        part(2,Vector3(1.88,.887,.812*side),Vector3(.157,.102,.157),STEEL,-PI/2)
        part(2,Vector3(1.936,.887,.812*side),Vector3(.11,.028,.11),Color("ede8cc"),-PI/2)
        part(0,Vector3(-1.883,.751,.805*side),Vector3(.105,.116,.211),Color("a13c2b"))
    for side in [-1,1]:
        part(2,Vector3(-1.87,1.15,side*0.89),Vector3(0.21,0.53,0.21),STEEL,PI/2)
        part(0,Vector3(1.94,0.87,side*0.77),Vector3(0.08,0.04,0.23),RUBBER)
    for j in range(8):
        part(0,Vector3(-1.869+j*0.082,1.202,0),Vector3(0.045,0.04,1.4),STEEL)
    part(0,Vector3(-1,0.93,1.14),Vector3(0.31,0.18,0.02),accent)
    if wheels:
        house(1.181,1.106,.706,.575,.919,.791,paint)
        part(0,Vector3(1.233,1.664,0),Vector3(.906,.09,1.438),shade)
        for side in [-1,1]:
            spar(Vector3(1.86,1.31,side*.612),Vector3(1.486,1.688,side*.611),.072,paint)
            spar(Vector3(1.58,1.358,side*.827),Vector3(1.46,1.725,side*1.141),.043,STEEL)
            part(0,Vector3(1.467,1.713,side*1.144),Vector3(.089,.236,.139),STEEL)
        part(0,Vector3(1.771,1.478,0),Vector3(.072,.292,1.373),GLASS,.277)
        part(0,Vector3(1.203,1.48,0),Vector3(.648,.239,1.622),GLASS)
    finish_shell()
    if kind == "air_defense":
        # Roof-mounted search sensor, optical window and a tapered protective housing.
        var sensor := Vector3(1.19,1.86,0)
        part(3,sensor,Vector3(0.54,0.35,0.54),shade)
        part(1,sensor+Vector3.UP*0.21,Vector3(0.49,0.38,0.49),paint.lightened(0.13))
        part(1,sensor+Vector3(0.19,0.21,0.105),Vector3(0.131,0.16,0.21),GLASS)
        for z in [-0.58,0,0.58]:
            for y in [1.62,2.06]:
                var p := Vector3(-0.84,y,z)
                part(2,p,Vector3(0.41,2.8,0.41),shade,-1.12)
                part(2,p+Vector3(1.24,0.6,0),Vector3(0.42,0.12,0.42),Color("c5bfa0"),-1.12)
        return
    var gun := kind == "artillery"
    var center := Vector3(-0.66 if wheels or gun else -0.14,1.5 if gun else 1.39,0)
    joint = "turret"
    pivot = center
    part(2,center-Vector3.UP*0.24,Vector3(1.48,0.21,1.48),STEEL)
    if gun:
        # Broad, rear-set howitzer housing with recessed panel lines.
        house(-.691,1.172,1.088,.758,.836,.877,paint)
        for side in [-1,1]:
            part(0,Vector3(-1.214,1.541,.814*side),Vector3(.568,.504,.074),shade)
            for j in range(4):
                part(0,Vector3(-1.31+j*.081,1.654,.866*side),Vector3(.029,.171,.035),STEEL)
            spar(Vector3(-.12,1.292,.289*side),Vector3(.938,2.062,.16*side),.122,shade)
    elif wheels:
        house(-.679,1.203,.754,.464,.676,.746,paint)
    else:
        # Creased, swept turret cheeks and bustle. Separate facets catch the sun.
        var footprint := PackedVector2Array([Vector2(-1.437,-.594),Vector2(-.367,-.867),
            Vector2(.35,-.835),Vector2(1.136,-.341),Vector2(1.136,.341),Vector2(.35,.835),
            Vector2(-.367,.867),Vector2(-1.437,.594)])
        skin(footprint,1.398,.251,.869,shade)
        plate(footprint,1.676,.278,paint,.768,Vector2(-.113,0),paint.darkened(.095))
        for side in [-1,1]:
            spar(Vector3(-1.535,1.519,side*.767),Vector3(-.316,1.519,side*.806),.038,STEEL)
            spar(Vector3(-1.524,1.247,side*.688),Vector3(-1.535,1.563,side*.767),.045,STEEL)
            spar(Vector3(-1.509,1.535,side*.763),Vector3(-1.509,1.535,0),.04,STEEL)
            for j in range(3):
                part(0,Vector3(-.461+.171*j,1.71,side*.416),Vector3(.13,.089,.174),GLASS)
    finish_shell(true)
    var roof := center+Vector3.UP*(0.42 if gun else 0.29)
    part(2,roof,Vector3(0.73,0.12,0.73),shade)
    part(0,roof+Vector3(0.12,0.12,0.19),Vector3(0.21,0.13,0.21),GLASS)
    part(2,roof+Vector3(-0.44,0.4,-0.25),Vector3(0.027,0.98,0.027),STEEL)
    for j in range(4):
        part(0,center+Vector3(-0.51+j*0.27,0,0.76),Vector3(0.24,0.29,0.18),shade,-0.17)
    for side in [-1,1]:
        part(0,center+Vector3(-0.43,0,side*0.71),Vector3(0.64,0.32,0.18),paint.darkened(0.16))
        part(0,center+Vector3(-0.48,0.03,side*0.856),Vector3(0.098,0.18,0.02),Color("e6d5a8"))
        for k in range(3):
            part(2,center+Vector3(0.27+k*0.12,0.14,side*0.72),Vector3(0.086,0.24,0.086),STEEL,-0.63,side*0.66)
    part(2,roof+Vector3(-0.26,0.09,0.33),Vector3(0.31,0.09,0.31),paint)
    part(2,roof+Vector3(0,0.16,-0.24),Vector3(0.1,0.32,0.1),shade)
    part(0,roof+Vector3(0.09,0.3,-0.24),Vector3(0.42,0.14,0.19),STEEL)
    part(2,roof+Vector3(0.57,0.317,-0.24),Vector3(0.047,0.69,0.047),RUBBER,PI/2)
    if not wheels:
        part(0,center+Vector3(-1.02,0,0),Vector3(0.41,0.38,1.22),shade)
        for z in [-0.38,0,0.38]:
            part(2,center+Vector3(-1.08,0.19,z),Vector3(0.25,0.33,0.25),Color("a7996d"),0,PI/2)
    var angle := 0.528 if gun else (0.29 if wheels else 0.046)
    var axis := Vector3(cos(angle),sin(angle),0)
    var length3 := 4.07 if gun else (2.24 if wheels else 3.74)
    part(2,center+axis*(length3-0.29),Vector3(0.147,0.084,0.147),Color("d2ceb3"),angle-PI/2)
    part(2,center+axis*(length3+0.116),Vector3(0.114,0.01,0.114),RUBBER,angle-PI/2)
    if gun:
        part(0,center+axis*length3,Vector3(.419,.184,.292),STEEL,angle)
        for j in range(3):
            part(0,center+axis*(length3-.116+j*.111),Vector3(.055,.119,.307),RUBBER,angle)
    # Thermal sleeve bands and a recessed bore.
    for ratio in [0.46,0.62,0.88]:
        part(2,center+axis*length3*ratio,Vector3(0.166,0.07,0.166),shade,angle-PI/2)
    for segment in [[length3/2,length3,0.13,paint],[0.88,1.01,0.33,shade],[length3*0.73,0.33,0.19,shade],[length3,0.23,0.19,STEEL]]:
        part(2,center+axis*float(segment[0]),Vector3(segment[2],segment[1],segment[2]),segment[3],angle-PI/2)

# A tapered sleeve or trouser leg, with creases at the cuff. The four
# pieces inherit the same stride transform, including when the unit moves.
func garment(a: Vector3,b: Vector3,width: float,cloth: Color):
    var along := b-a
    var orientation := Basis(Quaternion(Vector3.UP,along.normalized()))
    for strip in [[.47,1.08,1.0,cloth],[.73,.11,.909,cloth.darkened(.123)],[.823,.075,.882,cloth],[.934,.109,.804,cloth.darkened(.172)]]:
        var scale3 := Vector3(width*strip[2],along.length()*strip[1],width*strip[2]*1.048)
        var shape := 3 if strip[0]<.5 else 2
        if not groups.has(shape): groups[shape]=[]
        groups[shape].append([Transform3D(orientation*Basis.from_scale(scale3),a.lerp(b,strip[0])),strip[3],joint,pivot])

func trooper(p: Vector3, cloth: Color, accent: Color, index: int, low: bool):
    var vest := cloth.darkened(.284)
    var web := cloth.lightened(.138)
    var kneel := low and index==0
    var h := .578 if kneel else .881
    var chest := p+Vector3(0,h+.267,.121 if low else .041)
    var head := chest+Vector3(.033,.42,.091 if low else .059)
    for side in [-1,1]:
        var boot := p+Vector3(side*.167,.081,side*.168)
        var knee := p+Vector3(side*.164,.455,.087+side*.118)
        var hip := p+Vector3(side*.09,h,0)
        if kneel:
            boot.z += .197 if side==1 else -.297
            knee = p+Vector3(side*.154,.467 if side==1 else .094,.407 if side==1 else -.076)
        joint = "stride"
        pivot = hip
        part(0,boot+Vector3(0,-.06,.047),Vector3(.133,.041,.282),RUBBER)
        part(1,boot+Vector3(0,-.008,.057),Vector3(.146,.123,.277),Color("433e34"))
        part(2,boot+Vector3.UP*.076,Vector3(.138,.155,.159),Color("49463a"))
        for j in range(3):
            part(0,boot+Vector3(0,.062+j*.033,.079),Vector3(.087,.013,.027),RUBBER)
        garment(hip,knee,.204,cloth)
        garment(knee,boot+Vector3.UP*.121,.166,cloth.darkened(.084))
        part(0,hip.lerp(knee,.531)+Vector3(side*.081,.004,0),Vector3(.068,.175,.157),vest)
        part(0,hip.lerp(knee,.447)+Vector3(side*.09,.014,0),Vector3(.068,.047,.161),web)
        part(1,knee,Vector3(.16,.178,.169),vest)
        part(1,knee+Vector3(0,0,.077),Vector3(.138,.154,.087),Color("474e45"))
        for y in [-.039,.039]:
            part(0,knee+Vector3(0,y,.111),Vector3(.085,.014,.015),STEEL)
        joint = ""
    # Pelvis, jacket, plate carrier, side belt, pack and shoulder webbing.
    part(1,p+Vector3(0,h,0),Vector3(.397,.308,.298),cloth)
    part(1,chest,Vector3(.436,.586,.303),cloth)
    part(2,chest+Vector3(0,.277,.04),Vector3(.184,.209,.174),vest)
    part(0,chest+Vector3(0,-.012,-.195),Vector3(.378,.448,.191),vest)
    part(2,chest+Vector3(0,.195,-.211),Vector3(.121,.39,.124),cloth,PI/2)
    part(0,chest+Vector3(0,.018,.04),Vector3(.373,.414,.294),vest)
    part(0,chest+Vector3(0,-.19,0),Vector3(.414,.061,.334),RUBBER)
    part(0,chest+Vector3(0,-.191,.176),Vector3(.081,.052,.019),web)
    for i in range(4):
        var pouch:=chest+Vector3(-.132+i*.088,-.067,.214)
        part(0,pouch,Vector3(.081,.143,.069),cloth)
        part(0,pouch+Vector3.UP*.05,Vector3(.084,.039,.081),web)
        part(0,pouch+Vector3(0,-.002,.037),Vector3(.017,.116,.009),vest)
    for side in [-1,1]:
        part(0,chest+Vector3(.138*side,.143,.158),Vector3(.064,.238,.064),web,side*.156)
        part(0,chest+Vector3(.134*side,.113,.192),Vector3(.077,.049,.029),STEEL)
        part(0,chest+Vector3(.21*side,-.117,.019),Vector3(.064,.132,.154),cloth)
        part(0,chest+Vector3(.11*side,.006,-.293),Vector3(.032,.397,.021),web)
    part(0,chest+Vector3(-.187,.149,-.185),Vector3(.089,.178,.126),STEEL)
    spar(chest+Vector3(-.187,.21,-.193),chest+Vector3(-.258,.545,-.209),.011,STEEL)
    # Rim, jaw, side rails, visor and helmet mount, with a recessed eye line.
    part(1,head,Vector3(.216,.274,.234),Color("b08567"))
    part(1,head+Vector3(0,-.076,.043),Vector3(.21,.147,.176),vest)
    part(1,head+Vector3(0,.083,-.012),Vector3(.298,.229,.321),cloth)
    part(2,head+Vector3(0,.059,-.002),Vector3(.304,.028,.332),vest)
    part(0,head+Vector3(0,.103,.136),Vector3(.066,.072,.032),STEEL)
    part(1,head+Vector3(0,.006,.087),Vector3(.246,.082,.108),RUBBER)
    for side in [-1,1]:
        part(1,head+Vector3(side*.132,-.006,-.016),Vector3(.056,.118,.1),STEEL)
        part(1,head+Vector3(side*.052,.008,.128),Vector3(.108,.061,.045),GLASS)
        part(0,head+Vector3(side*.056,.024,.146),Vector3(.047,.009,.006),Color("a3c5c9"))
        spar(head+Vector3(side*.124,-.021,.027),head+Vector3(side*.059,-.128,.093),.016,RUBBER)
        if kneel:
            part(2,head+Vector3(side*.048,.102,.184),Vector3(.063,.107,.065),STEEL,0,PI/2)
            part(2,head+Vector3(side*.048,.102,.242),Vector3(.042,.011,.041),GLASS,0,PI/2)
    # Buttstock into shoulder, dominant hand at the grip and support hand forward.
    var slope := .018 if low else -.339
    var grip := chest+Vector3(.061,.199 if low else .072,.294)
    var axis := Vector3(cos(slope),sin(slope),0)
    var up := Vector3(-axis.y,axis.x,0)
    for side in [-1,1]:
        var shoulder := chest+Vector3(side*.203,.177,.017)
        var elbow := chest+Vector3(side*.281,-.019 if low else -.089,.182)
        var hand: Vector3 = grip+axis*(.186 if side>0 else -.11)-up*(.047 if side>0 else .074)+Vector3(0,0,.017)
        part(1,shoulder,Vector3(.174,.194,.19),cloth)
        garment(shoulder,elbow,.164,cloth)
        part(1,elbow,Vector3(.134,.141,.128),vest)
        garment(elbow,hand,.127,cloth.darkened(.108))
        part(1,hand,Vector3(.114,.113,.114),STEEL)
        part(0,shoulder+Vector3(.081*side,-.061,.027),Vector3(.036,.095,.108),vest)
    part(0,chest+Vector3(.303,.123,.067),Vector3(.018,.046,.07),accent)
    part(0,grip,Vector3(.582,.077,.062),RUBBER,slope)
    part(0,grip-axis*.252,Vector3(.162,.099,.067),Color("494c43"),slope)
    part(0,grip-up*.099,Vector3(.069,.165,.06),STEEL,slope+.11)
    part(0,grip+axis*.196,Vector3(.188,.082,.073),Color("514e41"),slope)
    for i in range(5):
        part(0,grip+axis*(.118+.033*i)+Vector3(0,0,.036),Vector3(.016,.045,.011),RUBBER,slope)
    spar(grip+axis*.281,grip+axis*.468,.028,STEEL)
    spar(grip+axis*.443,grip+axis*(.596 if low else .506),.043,RUBBER)
    part(0,grip-axis*.038+up*.05,Vector3(.134,.039,.062),STEEL,slope)
    part(2,grip-axis*.038+up*.085,Vector3(.055,.165,.051),RUBBER,slope-PI/2)

# The map shares one transparent 3D render per class across all visible formations.
func prepare_piece(kind: String):
    map_piece = true
    visible = false
    inspect(kind,0,3,Color("d8bb78"),false)
    var stage := $Model/Stage as SubViewport
    stage.reparent(self)
    stage.transparent_bg = true
    stage.size = Vector2i(256,192)
    stage.render_target_update_mode = SubViewport.UPDATE_ONCE
    camera.environment.ambient_light_energy = 0.76
    for child in stage.get_children():
        if child is DirectionalLight3D and child.rotation_degrees.x < -30:
            child.shadow_enabled = false
            child.light_energy = 1.04 if kind.begins_with("air/") or kind.begins_with("sea/") else 1.36
            child.rotation_degrees = Vector3(-42,32,0)
    var foot := kind in ["infantry","special_forces"]
    camera.size = 2.04 if foot else 4.22
    focus = Vector3(0,0.68 if kind=="special_forces" else 0.89,0) if foot else Vector3(0.49,1.07,0.17)
    if kind=="artillery": focus.y=1.32
    camera.position = focus+(Vector3(2.15,1.87,9) if foot else Vector3(4.13,3.75,9))
    if kind.begins_with("air/"):
        focus = Vector3.ZERO
        camera.size = 6.52 if kind in ["air/bomber","air/transport"] else 5.91
        camera.position = Vector3(3.1,9.2,5.65)
    elif kind.begins_with("sea/"):
        focus = Vector3(0,0.52,0)
        camera.size = 4.67 if kind=="sea/patrol" else 5.04
        camera.position = focus+Vector3(4.42,6.55,10)
    camera.look_at(focus)
    set_process(false)
    return stage

# A single indexed mesh for hand-shaped shells, decks, wings and inset panels.
# Cross-sections run from tail to nose on X. Godot faces are clockwise.
var sheet: SurfaceTool
var turning_shell: MeshInstance3D
var turn_origin := Vector3.ZERO

func face(a: Vector3,b: Vector3,c: Vector3,inside: Vector3,ink: Color):
    var n := (b-a).cross(c-a)
    if n.length_squared()<1e-14: return
    var flip := n.dot(a-inside)>0
    sheet.set_normal((-n if flip else n).normalized())
    sheet.set_color(ink)
    sheet.add_vertex(a)
    sheet.add_vertex(c if flip else b)
    sheet.add_vertex(b if flip else c)

func shell(rings: Array,ink: Color,cap: Color):
    if sheet==null:
        sheet = SurfaceTool.new()
        sheet.begin(Mesh.PRIMITIVE_TRIANGLES)
    var prev := PackedVector3Array()
    var mid := Vector3.ZERO
    for k in range(rings.size()):
        var row: PackedVector3Array = rings[k]
        var centre := Vector3.ZERO
        for p in row: centre += p
        centre /= row.size()
        for i in range(row.size()):
            var j := (i+1)%row.size()
            if k>0:
                var inside := (mid+centre)*0.5
                face(prev[i],prev[j],row[j],inside,ink)
                face(prev[i],row[j],row[i],inside,ink)
            if k==0:
                face(centre,row[i],row[j],rings[1][0],ink)
            if k==rings.size()-1:
                face(centre,row[i],row[j],mid,cap)
        prev=row
        mid=centre

func finish_shell(turning := false):
    if sheet==null: return
    var mat := StandardMaterial3D.new()
    mat.vertex_color_use_as_albedo=true
    mat.vertex_color_is_srgb=true
    mat.roughness=0.64
    if str(last[0]) in ["armor","artillery","mechanized","air_defense"]:
        mat.albedo_texture=pattern()
        mat.uv1_triplanar=true
        mat.uv1_world_triplanar=true
        mat.uv1_scale=Vector3.ONE*.52
    mat.metallic=0.16
    sheet.set_material(mat)
    sheet.index()
    var item := MeshInstance3D.new()
    item.mesh=sheet.commit()
    sheet=null
    root.add_child(item)
    if turning:
        turning_shell=item
        turn_origin=pivot

# Convex footprint, optional setbacks on the roof. Taper about the part centre
# so an off-centre bridge or wing does not shear towards the model origin.
func plate(plan: PackedVector2Array,top: float,depth: float,ink: Color,scale_top := 1.0,shift := Vector2.ZERO,edge := Color.TRANSPARENT):
    var centre := Vector2.ZERO
    for q in plan: centre+=q
    centre/=plan.size()
    var lower := PackedVector3Array()
    var upper := PackedVector3Array()
    for q in plan:
        var r: Vector2=centre+(q-centre)*scale_top+shift
        lower.append(Vector3(q.x,top-depth,q.y))
        upper.append(Vector3(r.x,top,r.y))
    shell([lower,upper],ink.darkened(0.16) if edge.a==0 else edge,ink)

func skin(plan: PackedVector2Array, y: float, depth: float, taper: float, tint: Color):
    var lower := PackedVector3Array()
    var upper := PackedVector3Array()
    for v in plan:
        lower.append(Vector3(v.x*taper,y-depth,v.y*taper))
        upper.append(Vector3(v.x,y,v.y))
    shell([lower,upper],tint.darkened(0.12),tint)

# Each station sets x, height of centreline, half beam and vertical radius.
func fairing(stations: Array,ink: Color,z := 0.0,sides := 20):
    var rings := []
    for s in stations:
        var row := PackedVector3Array()
        for j in range(sides):
            var angle := j*TAU/sides
            row.append(Vector3(s[0],s[1]+s[3]*cos(angle),z+s[2]*sin(angle)))
        rings.append(row)
    shell(rings,ink,ink)

func house(x: float,y: float,w: float,h: float,b: float,taper: float,ink: Color):
    plate(PackedVector2Array([Vector2(x-w,-b*0.82),Vector2(x-w*0.85,-b),
        Vector2(x+w*0.57,-b),Vector2(x+w,-b*0.57),Vector2(x+w,b*0.57),
        Vector2(x+w*0.57,b),Vector2(x-w*0.85,b),Vector2(x-w,b*0.82)]),y+h,h,ink,taper)

func spar(a: Vector3,b: Vector3,width: float,ink: Color):
    var batch := 6 if ink in [STEEL,RUBBER,GLASS] else 2
    if not groups.has(batch): groups[batch]=[]
    var delta := b-a
    var basis := Basis(Quaternion(Vector3.UP,delta.normalized())) * Basis.from_scale(Vector3(width,delta.length(),width))
    groups[batch].append([Transform3D(basis,(a+b)*0.5),ink,joint,pivot])

func ship(kind: String):
    var deck := Color("7791a0")
    var hull := Color("3d5466")
    var white := Color("c8d6d6")
    if kind in ["patrol","destroyer"]:
        combatant(kind=="patrol")
        return
    if kind == "submarine":
        fairing([[-3,0,.09,.104],[-2.343,0,.292,.29],[-1.39,0,.423,.404],
            [1.42,0,.433,.417],[2.413,0,.382,.361],[2.871,0,.271,.254],[3.087,0,.038,.047]],Color("354959"))
        part(1,Vector3(0.29,0.379,0),Vector3(4.28,0.252,0.634),STEEL)
        part(2,Vector3(-3,0,0),Vector3(0.42,0.26,0.42),Color("9e8866"),PI/2)
        for k in range(3):
            part(2,Vector3(-0.47-0.434*k,0.502,0),Vector3(0.262,0.054,0.262),Color("516371"))
        part(2,Vector3(0.29,1.16,0),Vector3(0.061,0.52,0.061),deck)
        part(0,Vector3(0.61,1.568,0),Vector3(0.199,0.079,0.087),white)
        part(1,Vector3(0.49,0.57,0),Vector3(1.03,1.11,0.42),RUBBER)
        part(0,Vector3(0.46,0.78,0),Vector3(0.39,0.08,1.61),hull)
        part(2,Vector3(0.56,1.26,0),Vector3(0.076,0.67,0.076),STEEL)
        # Control surfaces, sail windows and hatch details.
        for side in [-1,1]:
            part(0,Vector3(-2.6,-0.24,side*0.22),Vector3(0.34,0.58,0.078),hull,-0.32,-0.59*side)
            for k in range(4):
                part(0,Vector3(0.37+0.092*k,0.914,0.135*side),Vector3(0.058,0.047,0.037),GLASS)
        for k in range(4):
            part(0,Vector3(-1.58+k*0.235,0.455,0.089),Vector3(0.085,0.022,0.131),deck)
        part(0,Vector3(-2.48,0,0),Vector3(0.53,0.13,1.78),STEEL)
        part(0,Vector3(-2.48,0.36,0),Vector3(0.51,0.86,0.16),STEEL,-0.23)
        return
    var b := .755 if kind=="carrier" else .682
    var outline := PackedVector2Array([Vector2(-2.956,-.72*b),Vector2(-2.41,-b),
        Vector2(1.544,-b),Vector2(2.435,-.712*b),Vector2(3.198,-.119*b),
        Vector2(3.198,.119*b),Vector2(2.435,.712*b),Vector2(1.544,b),Vector2(-2.41,b),Vector2(-2.956,.72*b)])
    skin(outline,.241,.62,.851,hull)
    skin(outline,-.211,.126,.886,Color("944b3f"))
    skin(outline,.283,.052,.995,deck)
    for side in [-1,1]:
        for i in range(11):
            part(0,Vector3(-2.29+i*.361,.132,side*(b-.012)),Vector3(.168,.064,.041),STEEL)
        spar(Vector3(-2.39,.287,b*side),Vector3(1.59,.287,b*side),.032,white)
    if kind == "carrier":
        flight_deck()
    elif kind == "transport":
        house(-2.269,.28,.476,.55,.588,.85,white)
        bridge(Vector3(-2.226,.78,0),.623)
        part(3,Vector3(-2.557,1.14,0),Vector3(.331,.711,.466),STEEL)
        # Corrugated containers grouped into bays, with clear crane wells.
        var cargo := [Color("984a36"),Color("4b7587"),Color("bc9759"),Color("658b87"),Color("adb5ab")]
        for j in range(5):
            var x := -1.421+.724*j
            for k in range(4):
                for tier in range(1 if j==4 or (k+j)%4==0 else 2):
                    var paint: Color=cargo[(k*3+j*2+tier)%5]
                    var slot := Vector3(x,.457+.346*tier,k*.325-.4875)
                    part(0,slot,Vector3(.684,.327,.305),paint)
                    if k==0 or k==3:
                        for n in range(5):
                            part(0,slot+Vector3(-.228+n*.114,0,0),Vector3(.039,.286,.321),paint.darkened(.21))
        for x in [-1.785,.751]:
            part(2,Vector3(x,.863,0),Vector3(.117,1.15,.117),Color("bd9054"))
            spar(Vector3(x,1.205,0),Vector3(x+.821,1.493,0),.087,Color("ebc076"))
            spar(Vector3(x,1.457,0),Vector3(x+.78,1.52,0),.024,STEEL)
        house(2.234,.281,.376,.117,.383,.918,white)

func flight_deck():
    var chalk := Color("d1d8d4")
    var safety := Color("efb751")
    var deck := Color("536874")
    # Overhanging landing area to port, cut corners and a forward launch deck.
    var outline := PackedVector2Array([Vector2(-3.08,-.852),Vector2(-2.48,-1.035),
        Vector2(.957,-1.098),Vector2(2.711,-.741),Vector2(3.229,-.505),
        Vector2(3.229,.586),Vector2(1.419,1.136),Vector2(.744,1.246),
        Vector2(-2.56,.928),Vector2(-3.08,.67)])
    skin(outline,.481,.207,.891,Color("8396a2"))
    skin(outline,.503,.026,1.,deck)
    for side in [-1,1]:
        for x in [-1.91,-.214,1.25]:
            part(0,Vector3(x,.356,side*.949),Vector3(.692,.133,.163),Color("4d5c63"))
            part(0,Vector3(x,.441,side*.968),Vector3(.714,.041,.18),chalk)
        spar(Vector3(-2.998,.522,-.203+side*.344),Vector3(1.779,.522,.585+side*.344),.035,chalk)
        spar(Vector3(.604,.526,-.328+.203*side),Vector3(3.146,.526,-.246+.203*side),.041,STEEL)
    for i in range(12):
        var start := Vector3(-2.934+i*.382,.524,-.198+i*.063)
        spar(start,start+Vector3(.221,0,.036),.046,safety)
    for i in range(4):
        spar(Vector3(-2.422+i*.164,.54,-.484),Vector3(-2.566+i*.164,.54,.327),.024,STEEL)
    # Offset island with separate bridge wings, radomes and exhaust.
    bridge(Vector3(-.712,.512,-.777),.588)
    part(3,Vector3(-1.212,.805,-.783),Vector3(.474,.603,.388),Color("9baeb8"))
    part(2,Vector3(-1.212,1.099,-.783),Vector3(.299,.091,.265),STEEL)
    for i in range(2):
        part(1,Vector3(-.341+i*.194,.706,-.79),Vector3.ONE*.212,chalk)
    # Parked deck aircraft are part of the model, never simulated contacts.
    for x in [-2.325,-1.623,-.917,.256,.932,1.61]:
        var z: float = .653+.086*(x+2.325) if x<0 else -.787+.065*x
        var jet := Vector3(x,.587,z)
        part(1,jet,Vector3(.569,.105,.119),chalk)
        for side in [-1,1]:
            plate(PackedVector2Array([Vector2(x+.126,z),Vector2(x-.108,z+.214*side),
                Vector2(x-.173,z+.214*side),Vector2(x-.118,z)]),.603,.038,chalk)
            part(0,jet+Vector3(-.197,.047,.04*side),Vector3(.094,.134,.024),chalk,.34,.26*side)
        part(1,jet+Vector3(.118,.051,0),Vector3(.14,.063,.071),GLASS)

func combatant(patrol: bool):
    var hull := Color("4d626d")
    var deck := Color("6d8591")
    var sky := Color("9eb3bb")
    var rail := Color("c6cfcf")
    var b := .54 if patrol else .493
    var stern := -2.47 if patrol else -3.06
    var bow := 2.52 if patrol else 3.19
    var outline := PackedVector2Array([Vector2(stern,-b*.76),Vector2(stern+.31,-b*.93),
        Vector2(-.77,-b),Vector2(1.07,-b),Vector2(bow*.7,-b*.69),Vector2(bow,0),
        Vector2(bow*.7,b*.69),Vector2(1.07,b),Vector2(-.77,b),Vector2(stern+.31,b*.93),Vector2(stern,b*.76)])
    skin(outline,.17,.54,.841,hull)
    skin(outline,.222,.057,.99,deck)
    skin(outline,-.206,.063,.901,Color("283947"))
    for side in [-1,1]:
        spar(Vector3(stern+.2,.246,side*b*.85),Vector3(1.08,.246,side*b*.96),.032,rail)
        spar(Vector3(1.08,.246,side*b*.96),Vector3(bow*.71,.246,side*b*.65),.032,rail)
        for j in range(7):
            part(0,Vector3(-1.16+.307*j,.111,side*b),Vector3(.115,.042,.012),STEEL)
    if patrol:
        # Open working stern, rescue launch, swept wheelhouse and lattice mast.
        house(.119,.219,.924,.356,.428,.864,sky)
        house(.39,.542,.474,.236,.39,.762,rail)
        house(.391,.772,.395,.137,.352,1.085,GLASS)
        house(.39,.908,.453,.045,.413,.99,rail)
        for side in [-1,1]:
            spar(Vector3(-.58,.57,.24*side),Vector3(-.291,1.365,.05*side),.048,deck)
            spar(Vector3(-.12,.564,.196*side),Vector3(-.291,1.365,.05*side),.043,sky)
            spar(Vector3(.461,.747,.333*side),Vector3(.461,.943,.397*side),.034,sky)
            part(1,Vector3(-1.452,.346,side*.247),Vector3(1.111,.216,.276),Color("d96633"))
            part(1,Vector3(-1.514,.404,side*.247),Vector3(.765,.164,.221),STEEL)
            part(0,Vector3(1.317,-.022,side*.424),Vector3(.136,.385,.046),Color("ce5c3f"),-.48)
        part(2,Vector3(-.29,1.385,0),Vector3(.186,.214,.186),rail)
        part(0,Vector3(-.315,1.158,0),Vector3(.076,.073,.784),STEEL)
        part(3,Vector3(1.516,.344,0),Vector3(.324,.289,.308),deck)
        spar(Vector3(1.511,.438,0),Vector3(2.091,.567,0),.046,STEEL)
        return
    # Faceted superstructure, distinct hangar and forward launch cells.
    house(-.371,.219,1.505,.245,.456,.922,deck)
    house(.456,.438,.536,.286,.401,.765,sky)
    house(.497,.718,.371,.093,.333,1.083,GLASS)
    house(.49,.81,.433,.059,.369,.967,rail)
    house(.191,.846,.204,.519,.243,.498,deck)
    house(-1.43,.437,.435,.207,.408,.891,sky)
    part(0,Vector3(-1.874,.432,0),Vector3(.018,.345,.527),STEEL)
    for j in range(2):
        var x := -.52-.406*j
        house(x,.451,.184,.317,.304,.717,deck)
        house(x,.764,.124,.096,.232,.95,STEEL)
    for j in range(3):
        part(0,Vector3(.193,1.154+j*.151,0),Vector3(.077,.039,.846-j*.18),hull)
    part(1,Vector3(.186,1.533,0),Vector3(.217,.2,.221),rail)
    spar(Vector3(.18,1.34,0),Vector3(.18,1.893,0),.039,STEEL)
    for side in [-1,1]:
        part(1,Vector3(-.719,.525,side*.427),Vector3(.607,.127,.146),hull)
        part(1,Vector3(-1.322,.744,side*.173),Vector3(.207,.248,.201),rail)
        part(0,Vector3(.237,1.076,.19*side),Vector3(.208,.205,.025),hull,0,side*.18)
        for j in range(4):
            part(0,Vector3(1.228+j*.129,.248,side*.133),Vector3(.11,.051,.219),STEEL)
    var pad := Vector3(-2.462,.234,0)
    part(2,pad,Vector3(.712,.015,.712),rail)
    part(2,pad+Vector3.UP*.015,Vector3(.638,.013,.638),hull)
    for side in [-1,1]:
        part(0,pad+Vector3(0,.03,side*.125),Vector3(.333,.021,.043),rail)
    part(0,pad+Vector3.UP*.03,Vector3(.052,.022,.243),rail)
    house(1.989,.222,.213,.216,.183,.735,sky)
    spar(Vector3(1.99,.383,0),Vector3(2.736,.492,0),.056,STEEL)

func bridge(p: Vector3, scale3: float):
    var s := scale3
    for side in [-1,1]:
        part(0,p+Vector3(0.14,0.705,side*0.515)*s,Vector3(0.81,0.084,0.279)*s,Color("596e7e"))
        part(1,p+Vector3(0.39,0.805,side*0.58)*s,Vector3(0.089,0.09,0.077)*s,Color("bf5648") if side>0 else Color("4cb8a3"))
    part(3,p+Vector3.UP*0.4*s,Vector3(1.48,0.91,1.03)*s,Color("a3b6bd"))
    part(0,p+Vector3.UP*0.83*s,Vector3(1.16,0.18,0.94)*s,GLASS)
    part(0,p+Vector3.UP*0.98*s,Vector3(1.25,0.13,1.06)*s,Color("d5dad7"))
    part(2,p+Vector3.UP*1.49*s,Vector3(0.089,1.06,0.089)*s,STEEL)
    part(0,p+Vector3.UP*1.85*s,Vector3(0.8,0.12,0.13)*s,Color("c9ceca"))
    part(1,p+Vector3(0.34,1.22,0)*s,Vector3.ONE*0.35*s,Color("dddeda"))
    part(3,p+Vector3(-0.145,1.23,0)*s,Vector3(0.413,0.51,0.452)*s,Color("8196a2"))
    part(0,p+Vector3(0,1.53,0)*s,Vector3(0.179,0.067,1.095)*s,STEEL)
    for side in [-1,1]:
        part(2,p+Vector3(-0.4,1.29,side*0.351)*s,Vector3(0.039,0.58,0.039)*s,STEEL)
        part(1,p+Vector3(0,1.62,side*0.491)*s,Vector3.ONE*0.171*s,Color("e8d9bb"))
        for i in range(4):
            part(0,p+Vector3(-0.42+i*0.28,0.845,side*0.469)*s,Vector3(0.044,0.193,0.041)*s,Color("aec3cf"))

func aircraft(kind: String):
    if kind=="bomber":
        bomber()
        return
    if kind=="transport":
        airlifter()
        return
    var fighter := kind == "fighter"
    var drone := kind == "drone"
    var metal := Color("99b2bf")
    var trim := metal.darkened(0.32)
    if kind == "cas": metal = Color("829489")
    var diameter := 0.35 if drone else 0.57
    var sweep := 2.24 if fighter else 0.53
    var span := 2.17 if fighter else 2.98
    var chord := 0.42 if drone else (2.71 if fighter else 1.52)
    part(1,Vector3.ZERO,Vector3(5.96,diameter,diameter),metal)
    part(1,Vector3(-0.356,diameter*0.314,0),Vector3(3.74,diameter*0.514,diameter*0.63),trim)
    part(1,Vector3(2.55,0,0),Vector3(0.868,diameter*0.492,diameter*0.496),trim)
    if not drone:
        var canopy := Vector3(1.266,diameter*0.32,0)
        var length2 := 1.302
        part(1,canopy,Vector3(length2,diameter*0.608,diameter*0.763),Color("1b3347"))
        part(1,canopy+Vector3(0.127,diameter*0.133,0),Vector3(length2*0.732,diameter*0.397,diameter*0.613),Color("527f94"))
        part(1,canopy+Vector3(0.091,0.095,0),Vector3(0.072,diameter*0.544,diameter*0.767),metal)
    if fighter:
        part(2,Vector3(2.89,0,0),Vector3(0.044,0.604,0.044),STEEL,PI/2)
        part(1,Vector3(-0.843,0.042,0),Vector3(3.446,0.563,1.363),trim)
    for side in [-1,1]:
        var tip := 1.0-sweep
        var wing := PackedVector2Array([Vector2(1.0,0),Vector2(tip,span*side),Vector2(tip-chord*0.36,span*side),Vector2(1.0-chord,0)])
        if side<0: wing.reverse()
        skin(wing,0.04,0.124,0.97,metal)
        # Maintenance seams follow the swept leading edge.
        for j in range(1,4):
            var r := j*0.209
            var panel := Vector3(1.0-r*sweep-chord*(1.0-0.64*r)*0.46,0.049,side*span*r)
            part(0,panel,Vector3(chord*(1.0-0.64*r)*0.72,0.014,0.018),trim.lightened(0.12))
        if fighter:
            part(0,Vector3(-2.299,0.632,side*0.624),Vector3(0.517,0.073,0.058),trim,0.48,side*0.36)

        part(0,Vector3(tip-0.14,0.06,span*side),Vector3(0.47,0.078,0.091),Color("ba4431") if side>0 else Color("319a8b"))
        var fin := PackedVector2Array([Vector2(-1.537,0),Vector2(-2.399,1.227*side),Vector2(-2.927,1.227*side),Vector2(-2.603,0)])
        if side<0: fin.reverse()
        skin(fin,0.143,0.117,0.979,metal)
        var flap := PackedVector2Array([Vector2(1.0-chord*0.71,0),Vector2(tip-chord*0.21,span*side),Vector2(tip-chord*0.35,span*side),Vector2(1.0-chord,0)])
        if side<0: flap.reverse()
        skin(flap,0.059,0.028,1.0,trim)
        var insignia := Vector3(1-sweep*0.704-chord*0.21,0.083,side*span*0.704)
        part(2,insignia,Vector3(0.209,0.035,0.209),Color("d3dee2"))
        part(2,insignia+Vector3.UP*0.022,Vector3(0.139,0.027,0.139),Color("476079"))
        if fighter:
            part(1,Vector3(-0.828,0.109,side*0.419),Vector3(3.207,0.419,0.534),metal)
            part(2,Vector3(0.524,-0.078,side*0.431),Vector3(0.349,0.654,0.414),trim,PI/2)
            part(2,Vector3(0.852,-0.078,side*0.431),Vector3(0.259,0.057,0.328),RUBBER,PI/2)
        if kind=="cas":
            part(1,Vector3(-1.41,0.228,side*0.551),Vector3(1.67,0.609,0.561),trim)
            part(2,Vector3(-0.791,0.241,side*0.551),Vector3(0.414,0.175,0.414),STEEL,PI/2)
        if fighter or drone:
            part(0,Vector3(-2.18,0.42,side*0.46),Vector3(0.66,0.91,0.085),metal,0.48,side*0.36)
        if not drone:
            part(0,Vector3(-1.9,0.15,side*0.76),Vector3(0.084,0.064,0.58),Color("4a667c"))
            if fighter:
                part(2,Vector3(-2.363,0,side*.418),Vector3(.431,.337,.432),STEEL,PI/2)
                part(2,Vector3(-2.523,0,side*.418),Vector3(.342,.042,.342),RUBBER,PI/2)
    if fighter:
        for side in [-1,1]:
            part(2,Vector3(-0.46,0.094,side*1.67),Vector3(0.092,1.12,0.092),STEEL,PI/2)
    if not fighter and not drone:
        part(0,Vector3(-2.26,0.48,0),Vector3(0.76,1.13,0.13),metal,0.48)
    if drone:
        part(0,Vector3(-2.93,0,0),Vector3(0.08,0.1,1.48),STEEL)
        part(1,Vector3(1.77,-0.13,0),Vector3(0.47,0.42,0.41),GLASS)

# Each air role has its own planform and fuselage stations.
func bomber():
    var skin_color := Color("8298ab")
    var edge := Color("536981")
    fairing([[-3.12,0,.026,.042],[-2.4,.04,.145,.14],[-1.33,.06,.255,.23],
        [.2,.075,.33,.26],[1.63,.055,.288,.24],[2.46,.048,.182,.171],[3.12,.01,.008,.009]],skin_color)
    for side in [-1,1]:
        # Long cranked wing with a tapered outer panel, flush intakes and twin exhausts.
        plate(PackedVector2Array([Vector2(2.04,0),Vector2(-1.48,3.22*side),
            Vector2(-1.97,3.22*side),Vector2(-1.56,1.05*side),Vector2(-1.31,0)]),.09,.14,skin_color)
        plate(PackedVector2Array([Vector2(-1.45,1.22*side),Vector2(-1.8,3.13*side),
            Vector2(-1.94,3.13*side),Vector2(-1.59,1.22*side)]),.101,.017,edge)
        plate(PackedVector2Array([Vector2(-1.86,0),Vector2(-2.82,1.06*side),
            Vector2(-3.06,1.06*side),Vector2(-2.68,0)]),.1,.084,skin_color)
        for j in range(2):
            var z: float=side*(.434+.28*j)
            fairing([[-1.86,.032,.107,.116],[-1.51,.061,.134,.156],[.23,.05,.145,.146],[.49,.07,.114,.094]],edge,z,12)
            part(2,Vector3(.5,.066,z),Vector3(.161,.024,.185),RUBBER,PI/2)
            part(2,Vector3(-1.95,.024,z),Vector3(.198,.242,.198),STEEL,PI/2)
        # Inspection panels and a low-visibility roundel on each upper wing.
        for k in range(3):
            var t := .98+.68*k
            spar(Vector3(-1.314-.197*t,.108,t*side),Vector3(1.94-1.094*t,.108,t*side),.023,edge)
        part(2,Vector3(-.991,.113,side*2.062),Vector3(.234,.024,.234),Color("b1c4cb"))
        part(2,Vector3(-.991,.13,side*2.062),Vector3(.143,.023,.143),edge)
        spar(Vector3(1.74,.104,side*.27),Vector3(-1.5,.104,side*3.19),.027,Color("98aab5"))
    part(1,Vector3(1.86,.244,0),Vector3(.71,.17,.416),GLASS)
    part(0,Vector3(1.9,.299,0),Vector3(.06,.051,.327),skin_color)
    part(0,Vector3(-2.41,.395,0),Vector3(.56,.95,.067),edge,.61)
    part(0,Vector3(-2.74,.767,0),Vector3(.35,.094,.081),skin_color)

func airlifter():
    var ink := Color("96a9b2")
    var trim := Color("617787")
    # Deep hold, raised aft ramp, high wing and high horizontal stabiliser.
    fairing([[-3.01,.37,.05,.078],[-2.72,.316,.156,.155],[-1.51,.03,.424,.429],
        [-.95,0,.465,.493],[1.45,0,.47,.496],[2.11,0,.437,.45],[2.51,-.046,.341,.363],[2.81,-.136,.213,.199],[2.94,-.15,.04,.064]],ink)
    part(1,Vector3(2.37,.229,0),Vector3(.58,.246,.702),GLASS)
    part(0,Vector3(2.49,.281,0),Vector3(.23,.125,.044),trim,-.38)
    part(0,Vector3(-2.456,.719,0),Vector3(.747,1.36,.124),trim,.48)
    for side in [-1,1]:
        plate(PackedVector2Array([Vector2(.92,0),Vector2(-.41,3.12*side),Vector2(-.98,3.12*side),Vector2(-.87,0)]),.412,.149,ink)
        plate(PackedVector2Array([Vector2(-.69,.62*side),Vector2(-.86,3.08*side),Vector2(-.968,3.08*side),Vector2(-.91,.62*side)]),.422,.021,trim)
        plate(PackedVector2Array([Vector2(-2.12,0),Vector2(-2.85,1.32*side),Vector2(-3.17,1.32*side),Vector2(-3.02,0)]),1.337,.079,ink)
        part(0,Vector3(-.741,.51,3.102*side),Vector3(.48,.301,.053),trim,0,.23*side)
        part(1,Vector3(-.18,-.23,.405*side),Vector3(2.71,.511,.436),trim)
        for j in range(2):
            var z: float=(1.086+j*1.074)*side
            var x := .47-.422*j
            part(0,Vector3(x,.219,z),Vector3(1.012,.234,.065),trim)
            part(2,Vector3(x,-.052,z),Vector3(.541,1.076,.541),trim,PI/2)
            part(2,Vector3(x+.449,-.052,z),Vector3(.562,.185,.562),Color("cdd4d4"),PI/2)
            part(2,Vector3(x+.548,-.052,z),Vector3(.443,.025,.443),STEEL,PI/2)
            part(2,Vector3(x+.565,-.052,z),Vector3(.116,.039,.116),ink,PI/2)
            part(3,Vector3(x-.611,-.052,z),Vector3(.445,.229,.445),STEEL,PI/2)
        for j in range(4):
            part(2,Vector3(1.744-.28*j,.093,.453*side),Vector3(.075,.038,.075),GLASS,0,PI/2)
