extends Control
# A small, isolated 3D stage. Rebuild only when the displayed state changes.
var map_piece := false
var weather:=0
var city_scene:RefCounted
var root: Node3D
var camera: Camera3D
var last := []
var clock := 0.0
var focus := Vector3.ZERO
var radius := 10.0
var expanded := false
var yaw_offset := 0.
var tilt_offset := 0.
var preview_zoom := 1.
var base_size := 0.
var expand_button: Button
var pending_city := false
var field_cache:Dictionary={}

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
    if map_piece or not $Model.is_visible_in_tree() or not root: return
    if expanded:
        var target:=base_size/preview_zoom
        if absf(target-camera.size)>.0001:
            camera.size=lerpf(camera.size,target,1.-exp(-delta*19.))
            frame()
    if animated: tick_pose(delta)

var facing := 0

func face_line(attacking: bool):
    facing = 1 if attacking else -1

func frame():
    if not last.is_empty() and last[0]=="city":
        var az := .304+(.0 if expanded else .062*sin(clock*.139))+yaw_offset
        camera.position=focus+16.*Vector3(sin(az),.626+tilt_offset,cos(az))
        camera.look_at(focus)
        return
    var angle := .52+(.0 if expanded else .09*sin(clock*.28))
    if not last.is_empty() and last[0]=="special_forces": angle=-.46+(.0 if expanded else .067*sin(clock*.28))
    if facing != 0: angle = -facing * absf(angle)
    angle+=yaw_offset
    # Optical zoom must not switch viewing angle mid-scroll.
    var extent:=base_size if expanded and base_size>0. else camera.size
    var elevation:=(.49 if extent>5. else .32)+tilt_offset
    camera.position = focus + radius * Vector3(sin(angle),elevation,cos(angle))
    camera.look_at(focus)

const FieldStage=preload("res://scripts/FieldStage.gd")
const CityScene=preload("res://scripts/CityDiorama.gd")
var district := ["Tower",false,false,0,0,false,2]
var prefer_city := true
var city_enabled := true

func city_context(style:String,capital:bool,dry:bool,industry:int,damage:int,night:bool,lights:int,enabled:=true):
    district=[style,capital,dry,industry,damage,night,lights]
    if city_enabled!=enabled:
        city_enabled=enabled
        $Switch.set_pressed_no_signal(enabled and prefer_city)
        show_model($Switch.button_pressed)

# The enlarged inspector uses a separate snapshot of the visible model.
# It cannot change a campaign order or hold on to an out-of-sight live unit.
func expand_view():
    if last.is_empty() or map_piece or expanded: return
    var dialog:=AcceptDialog.new()
    dialog.title=("Province study" if last[0]=="city" else "Formation study")+"   ·   Drag to orbit   /   Scroll to zoom   /   Double-click to reset"
    dialog.ok_button_text="Close"
    dialog.exclusive=true
    add_child(dialog)
    var view=load("res://scenes/Inspection.tscn").instantiate()
    view.expanded=true
    view.clock=clock
    view.travel=travel
    view.stride_weight=stride_weight
    view.activity(walking,animated,show_effects)
    dialog.add_child(view)
    view.district=district.duplicate()
    view.weather=weather
    view.facing=facing
    view.field_cache=field_cache
    view.inspect.callv(last.slice(0,7))
    view.show_model(true)
    view.get_node("Switch").hide()
    view.mouse_filter=Control.MOUSE_FILTER_STOP
    view.mouse_default_cursor_shape=Control.CURSOR_DRAG
    view.gui_input.connect(view.orbit)
    view.base_size=view.camera.size
    dialog.visibility_changed.connect(func():
        if not dialog.visible: dialog.queue_free())
    var width:=mini(1060,mini(int(get_viewport_rect().size.x*.86),int(get_viewport_rect().size.y*1.45)))
    dialog.popup_centered(Vector2i(width,int(width*.502)+58))
    return view

func orbit(event: InputEvent):
    if event is InputEventMouseMotion and (event.button_mask & MOUSE_BUTTON_MASK_LEFT) != 0:
        var limit:=.38 if last[0]=="city" else 1.15
        yaw_offset=clampf(yaw_offset-event.relative.x*.004,-limit,limit)
        tilt_offset=clampf(tilt_offset+event.relative.y*.003,-.136,.34)
    if event is InputEventMouseButton and event.pressed:
        if event.button_index==MOUSE_BUTTON_LEFT and event.double_click:
            yaw_offset=0.
            tilt_offset=0.
            preview_zoom=1.
        if event.button_index==MOUSE_BUTTON_WHEEL_UP: preview_zoom=minf(2.,preview_zoom*1.12)
        if event.button_index==MOUSE_BUTTON_WHEEL_DOWN: preview_zoom=maxf(1.,preview_zoom/1.12)
    frame()

func expansion_control():
    if expand_button or map_piece or expanded or facing!=0: return
    expand_button=Button.new()
    expand_button.text="Expand"
    expand_button.tooltip_text="Open a larger 3D study. Drag to rotate and scroll to zoom. The campaign clock is unchanged."
    expand_button.position=Vector2(6,6)
    expand_button.pressed.connect(expand_view)
    add_child(expand_button)

func show_model(enable: bool):
    if not last.is_empty() and last[0]=="city" and city_enabled: prefer_city=enable
    if enable and pending_city:
        pending_city=false
        CityScene.new().build(self,district,last[1],last[2],last[3],last[6])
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
    var key := [kind, location, level, accent, fighting, terrain, coastal, district, city_enabled, kind=="special_forces" and walking,weather]
    if key == last: return
    if last.is_empty() or last[0]!=kind or fighting:
        if not expanded:
            stride_weight=0.
            travel=0.
    last = key
    if not map_piece: illustrate(kind, level, fighting, terrain, coastal)
    expansion_control()
    pending_city=false
    city_scene=null
    rig_material=null
    legs.clear()
    soil=null
    torso_shell=null
    helmet_shell=null
    plume=null
    source=Vector3.ZERO
    foot_model=false
    turn_origin=Vector3.ZERO
    joint=""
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
    if city:
        if not opened:
            opened=true
            $Switch.set_pressed_no_signal(city_enabled)
            show_model(city_enabled)
        pending_city=not $Model.visible
        if not pending_city: CityScene.new().build(self,district,location,level,accent,coastal)
        return
    if not opened and not map_piece:
        opened = true
        $Switch.button_pressed = true
    var mounted := kind in ["armor","artillery","air_defense","mechanized"]
    camera.size = (4.52 if kind=="artillery" else 3.84) if mounted else 2.13
    focus = Vector3(.32,1.31 if kind=="artillery" else 1.,.16) if mounted else Vector3(0,.732 if (kind=="special_forces" and not walking) or fighting else .916,0)
    if kind=="air_defense": focus=Vector3(0,1.341,0)
    if fighting and mounted: camera.size*=1.12
    if not map_piece:
        var field:=FieldStage.new()
        field.cached=field_cache
        soil=field.build(root,location,mounted,fighting,terrain)
        soil.set_shader_parameter("weather",weather)
        camera.environment.background_color=[Color("b9c6b8"),Color("788b96"),Color("ccd7e2")][weather]
        camera.environment.ambient_light_color=[Color("b5c5d6"),Color("98b1c3"),Color("b7cbdc")][weather]
        camera.environment.ambient_light_energy=.93
        for light in camera.get_parent().get_children():
            if light is DirectionalLight3D and light.shadow_enabled:
                light.rotation_degrees=Vector3(-46,34,0)
                light.light_energy=[1.03,.78,.965][weather]
                light.light_color=[Color("ffefd8"),Color("d2e0ed"),Color("fff2e3")][weather]
                light.directional_shadow_max_distance=24.
                light.shadow_normal_bias=.46
                light.shadow_bias=.042
    frame()
    var paint := (Color("717861") if mounted else Color("79785f")).darkened(clampf((3-level)*0.07,0,0.24))
    if kind == "special_forces": paint = Color("47565c")
    if facing != 0:
        paint = paint.lerp(accent,0.22)
        if mounted and facing < 0: root.scale.x = -1.0
    if mounted:
        vehicle(kind,paint,accent)
    else:
        foot_model=true
        knee_down=fighting or (kind=="special_forces" and not walking)
        trooper(Vector3(0,0.012,0),paint,accent,0,knee_down)
    joint=""
    if fighting and not map_piece:
        if source!=Vector3.ZERO: discharge()
    if soil and foot_model: foot_shadows([Transform3D.IDENTITY,Transform3D.IDENTITY])
    assemble()

var opened := false
var groups := {}
var joint := ""
var pivot := Vector3.ZERO
# 1 body, 2 head, 3..8 leg chains, 9 turret, 10 barrel. The shader
# evaluates wheel and belt motion from a single distance, without per-shoe calls.
const BIND:={"body":1,"helmet":2,"thigh":3,"shin":4,"boot":5,
    "turret":9,"barrel":10,"wheel":11,"track":12,"arms":13}
var pose_rows:=PackedVector4Array()
var rig_material:ShaderMaterial

func bind_pose(index:int,x:Transform3D):
    var i:=(index-1)*3
    pose_rows[i]=Vector4(x.basis.x.x,x.basis.x.y,x.basis.x.z,x.origin.x)
    pose_rows[i+1]=Vector4(x.basis.y.x,x.basis.y.y,x.basis.y.z,x.origin.y)
    pose_rows[i+2]=Vector4(x.basis.z.x,x.basis.z.y,x.basis.z.z,x.origin.z)

func set_running(meters:float):
    var radius:=.4 if last[0]=="mechanized" else (.409 if last[0]=="air_defense" else .26)
    rig_material.set_shader_parameter("running",Vector4(fposmod(meters,BELT),-fposmod(meters/radius,TAU),RUN,RADIUS))


# Shared class stages and live inspectors run the same pose solver. Angles
# and offsets are always evaluated from rest. No transform is integrated.
var legs:=[]
var torso_shell:MeshInstance3D
var helmet_shell:MeshInstance3D
var neck:=Vector3.ZERO
var barrel_axis:=Vector3.RIGHT
var walking:=false
var animated:=true
var show_effects:=true
var soil:ShaderMaterial
var plume:MeshInstance3D
var source:=Vector3.ZERO
var plume_size:=1.
const DISCHARGE=preload("res://scripts/Discharge.gdshader")

func discharge():
    var quad:=QuadMesh.new()
    var mat:=Finish.make(DISCHARGE)
    mat.set_shader_parameter("scale_fx",plume_size)
    quad.material=mat
    plume=MeshInstance3D.new()
    plume.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    plume.extra_cull_margin=2.
    plume.mesh=quad
    plume.visible=false
    root.add_child(plume)

var travel:=0.
var stride_weight:=0.
var foot_model:=false
var knee_down:=false
var arm_origin:=Vector3.ZERO
var sway_origin:=Vector3.ZERO

func activity(marching:bool,enabled:bool,effects:=true):
    show_effects=effects
    if plume and not effects: plume.visible=false
    walking=marching
    animated=enabled
    if not enabled and (clock>0. or travel>0.):
        stride_weight=0.
        travel=0.
        clock=0.
        if root and not last.is_empty():
            if city_scene: city_scene.animate(0.)
            elif last[0]!="city": motion(0.,false,0.,0.)
            frame()

func tick_pose(delta:float):
    var dt:=minf(.08,delta)
    clock+=dt
    var target:=1. if walking and not last[4] else 0.
    var prev:=stride_weight
    stride_weight=lerpf(prev,target,1.-exp(-dt*9.))
    if absf(target-stride_weight)<.001: stride_weight=target
    travel+=dt*(prev+stride_weight)*.5
    if city_scene: city_scene.animate(clock)
    elif last[0]!="city": motion(clock,last[4],stride_weight,travel)
    frame()

func around(at:Vector3,rot:Basis,delta:=Vector3.ZERO)->Transform3D:
    return Transform3D(rot,at+delta-rot*at)

# Two-link leg with a level planted sole. The support foot travels at constant
# speed, then swings forward on a cubic with matching entry and exit velocity.
func step_leg(rest:Array,phase:float,body:Transform3D,weight:float)->Array:
    if weight==0.: return [Transform3D.IDENTITY,Transform3D.IDENTITY,Transform3D.IDENTITY]
    var hip:Vector3=rest[0]
    var knee:Vector3=rest[1]
    var ankle:Vector3=rest[2]
    var side:=signf(hip.x)
    var u:=fposmod(phase+(.5 if side<0. else 0.),1.)
    var swing:=clampf((u-.58)/.42,0.,1.)
    var reach:=.226-.452*u/.58+(.452/.58)*smoothstep(0.,1.,swing)
    var lift:=pow(sin(swing*PI),2.)
    var goal:=ankle.lerp(Vector3(.128*side,ankle.y+.116*lift,reach),weight)
    var h:=body*hip
    var dir:=(goal-h).normalized()
    var a:=hip.distance_to(knee)
    var b:=knee.distance_to(ankle)
    var length:=clampf(goal.distance_to(h),absf(a-b)+.001,a+b-.0001)
    var along:=(length*length+a*a-b*b)/(2.*length)
    var pole:=knee-hip
    pole=pole.lerp(Vector3(.08*side,0,1),weight)
    var bend:=(pole-dir*pole.dot(dir)).normalized()
    var k:=h+dir*along+bend*sqrt(maxf(0.,a*a-along*along))
    var foot:=h+dir*length
    var thigh_rot:=Basis(Quaternion((knee-hip).normalized(),(k-h).normalized()))
    var shin_rot:=Basis(Quaternion((ankle-knee).normalized(),(foot-k).normalized()))
    var toe:=Basis(Vector3.RIGHT,.31*sin(swing*TAU)*lift*weight)
    return [around(hip,thigh_rot,h-hip),around(knee,shin_rot,k-knee),around(ankle,toe,foot-ankle)]

# Closed belt with tangents at the idlers. Every shoe follows the same path.
const RUN:=3.39
const RADIUS:=.286
const BELT:=2.*RUN+TAU*RADIUS
const SHOES:=58
func shoe_pose(distance:float,side:float)->Transform3D:
    var d:=fposmod(distance,BELT)
    var angle:=0.
    var x:=RUN*.5-d
    if d>RUN+PI*RADIUS:
        angle=PI+clampf((d-2.*RUN-PI*RADIUS)/RADIUS,0.,PI)
        x=minf(RUN*.5,d-RUN-PI*RADIUS-RUN*.5)
    elif d>RUN:
        angle=(d-RUN)/RADIUS
        x=-RUN*.5
    var at:=Vector3(x-RADIUS*sin(angle),.374-RADIUS*cos(angle),side*.901)
    return Transform3D(Basis(Vector3.BACK,-angle),at)

func foot_shadows(boots:Array):
    for i in range(2):
        var point:Vector3=boots[i]*(legs[i][2]+Vector3(0,-.205,.046))
        soil.set_shader_parameter("left_boot" if i==0 else "right_boot",point)

func motion(t:float,firing:bool,weight:=1.,distance:=-1.):
    var path:=distance if distance>=0. else t
    var age:=fposmod(t,1.6)
    var impulse:=smoothstep(0.,.043,age)*(1.-smoothstep(.054,.419,age)) if firing else 0.
    var phase:=path*.927
    var stride:=phase*TAU
    var body:=Transform3D.IDENTITY
    var arms:=Transform3D.IDENTITY
    var glance:=Transform3D.IDENTITY
    var chains:=[]
    if foot_model:
        var walk:=0. if knee_down or firing else weight
        var breath:=sin(t*2.43)*.008+sin(t*1.21)*.003
        var lean:=Vector3(.034*sin(stride)*walk-.031*impulse,breath+(.014*cos(stride*2.)-.031)*walk,.011*sin(stride*2.)*walk)
        var turn:=Basis.from_euler(Vector3(.062*walk+breath,.071*sin(stride+.35)*walk+.019*sin(t*1.137),.025*impulse-.024*cos(stride)*walk))
        body=around(sway_origin,turn,lean)
        # Counter-rotate the held weapon and both hands together about the
        # shoulder line. The stock absorbs the first part of the recoil.
        var brace:=Vector3(-.031*walk-.5*breath,-.041*sin(stride+.18)*walk,
            -.018*sin(2.*stride)*walk+.050*impulse)
        arms=body*around(arm_origin,Basis.from_euler(brace),Vector3.LEFT*.018*impulse)
        var look:=.093*sin(t*.834)+.037*sin(t*1.895)
        glance=body*around(neck,Basis.from_euler(Vector3(.021*sin(t*1.81),look*(.18 if firing else 1.),.011*sin(t*1.6))))
        if torso_shell: torso_shell.transform=body
        if helmet_shell: helmet_shell.transform=glance
        for leg in legs: chains.append(step_leg(leg,phase,body,walk))
        if soil:
            foot_shadows([chains[0][2],chains[1][2]])
            soil.set_shader_parameter("offset",Vector2(0,.452/.58*phase))
    var pitch:=.009*weight*sin(8.31*path)+.016*impulse
    var yaw:=sin(t*.93)*(.164 if firing else .063)+.024*sin(t*1.63)
    var slew:=around(turn_origin,Basis(Vector3.UP,yaw)*Basis(Vector3.BACK,pitch))
    var barrel:=slew*Transform3D(Basis.IDENTITY,-barrel_axis*impulse*.226)
    if turning_shell: turning_shell.transform=slew
    if plume:
        plume.visible=firing and show_effects and age<1.02
        if plume.visible:
            var socket:=arms if foot_model else barrel
            plume.position=socket*source+plume_size*(Vector3.UP*.36*age+barrel_axis*(.19*sqrt(age)+.048))
            plume.mesh.material.set_shader_parameter("age",age)
    var speed:=.98
    if soil and not foot_model: soil.set_shader_parameter("offset",Vector2(speed*path,0))
    if foot_model:
        bind_pose(1,body)
        bind_pose(2,glance)
        bind_pose(11,arms)
        for leg in range(2):
            for segment in range(3): bind_pose(3+3*leg+segment,chains[leg][segment])
    else:
        bind_pose(9,slew)
        bind_pose(10,barrel)
        set_running(path*speed)
    rig_material.set_shader_parameter("pose",pose_rows)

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

const Finish=preload("res://scripts/Finish.gd")

func assemble():
    finish_shell()
    rig_material=Finish.equipment(last[0],false,weather,root.scale.x,map_piece)
    pose_rows.resize(33)
    for i in range(1,12): bind_pose(i,Transform3D.IDENTITY)
    rig_material.set_shader_parameter("pose",pose_rows)
    set_running(0.)
    for batch_key in groups:
        var shape := int(batch_key)%4
        var mesh: PrimitiveMesh
        if shape == 0: mesh = BoxMesh.new()
        elif shape == 1:
            var sphere := SphereMesh.new()
            sphere.radius = 0.5
            sphere.height = 1
            sphere.radial_segments = 9 if map_piece else 12
            sphere.rings = 4 if map_piece else 6
            mesh = sphere
        else:
            var cylinder := CylinderMesh.new()
            cylinder.height = 1
            cylinder.radial_segments = 8 if shape == 3 else (12 if map_piece else 18)
            cylinder.bottom_radius = 0.5
            cylinder.top_radius = 0.36 if shape == 3 else 0.5
            mesh = cylinder
        mesh.material = rig_material
        var mm := MultiMesh.new()
        mm.transform_format = MultiMesh.TRANSFORM_3D
        mm.use_colors = true
        mm.use_custom_data = true
        mm.mesh = mesh
        mm.instance_count = groups[batch_key].size()
        for j in range(mm.instance_count):
            mm.set_instance_transform(j,groups[batch_key][j][0])
            mm.set_instance_color(j,groups[batch_key][j][1])
            var entry: Array = groups[batch_key][j]
            var anchor:Vector3=entry[3]
            var bone:int=BIND.get(entry[2],0)
            if bone>=3 and bone<=5 and anchor.x>0: bone+=3
            var id:=1 if entry[1]==STEEL else (2 if entry[1]==RUBBER else (3 if entry[1]==GLASS else 0))
            mm.set_instance_custom_data(j,Color(anchor.x,anchor.y,bone,id+(8 if shape==0 else 0)))
        var batch := MultiMeshInstance3D.new()
        batch.multimesh = mm
        batch.extra_cull_margin=1.35
        root.add_child(batch)
    groups.clear()
    joint = ""

# Chunky tire tread rotates with the actual axle, never the hull.
func tread(hub:Vector3,d:float):
    pivot=hub
    joint="wheel"
    for j in range(20):
        var theta:=TAU*j/20.
        part(0,hub+Vector3(cos(theta),sin(theta),0)*d*.487,
            Vector3(.047,d*.108,.392),RUBBER,theta)
    joint=""

func launcher(paint:Color,accent:Color):
    var deep:=paint.darkened(.287)
    var trim:=paint.lightened(.167)
    # Three-axle truck with a forward cab and an open chassis under the rack.
    part(0,Vector3(0,.548,0),Vector3(4.508,.299,1.206),STEEL)
    part(0,Vector3(-.548,.816,0),Vector3(3.391,.168,1.873),deep)
    house(1.472,.661,.754,.513,.971,.961,paint)
    house(1.446,1.159,.706,.612,.934,.818,paint)
    part(0,Vector3(1.383,1.786,0),Vector3(1.294,.092,1.642),trim)
    part(0,Vector3(2.196,.946,0),Vector3(.176,.443,1.226),RUBBER)
    for j in range(5):
        part(0,Vector3(2.289,.783+j*.079,0),Vector3(.03,.032,1.123),deep)
    part(0,Vector3(2.216,.593,0),Vector3(.233,.171,1.88),STEEL)
    for side in [-1,1]:
        part(0,Vector3(2.098,1.432,side*.396),Vector3(.091,.421,.731),GLASS,.235)
        part(0,Vector3(2.154,1.539,side*.396),Vector3(.019,.041,.664),Color("7097a2"),.235)
        part(0,Vector3(1.469,1.43,.871*side),Vector3(.749,.359,.119),GLASS)
        part(0,Vector3(1.455,1.116,.953*side),Vector3(.871,.244,.049),deep)
        part(0,Vector3(1.237,1.164,.989*side),Vector3(.173,.041,.035),STEEL)
        part(0,Vector3(2.207,.828,.781*side),Vector3(.121,.16,.241),Color("f2ddbb"))
        part(0,Vector3(1.606,1.099,.987*side),Vector3(.269,.132,.03),accent)
        spar(Vector3(1.858,1.174,.952*side),Vector3(1.691,1.657,1.137*side),.04,STEEL)
        part(0,Vector3(1.69,1.646,1.138*side),Vector3(.082,.221,.154),STEEL)
        for x in [-1.749,-.858,1.437]:
            var hub:=Vector3(x,.418,.841*side)
            joint="wheel"
            pivot=hub
            part(2,hub,Vector3(.818,.39,.818),RUBBER,0,PI/2)
            part(2,hub,Vector3(.564,.419,.564),deep,0,PI/2)
            part(2,hub,Vector3(.343,.448,.343),paint,0,PI/2)
            tread(hub,.819)
            part(0,hub+Vector3.UP*.459,Vector3(.874,.061,.479),paint)
        part(0,Vector3(.133,.578,.718*side),Vector3(.827,.444,.499),deep)
        for j in range(2):
            part(0,Vector3(-.139+.511*j,.573,.98*side),Vector3(.048,.454,.057),STEEL)
        spar(Vector3(-.48,.92,.576*side),Vector3(.219,1.551,.576*side),.128,STEEL)
    part(2,Vector3(-1.253,1.061,0),Vector3(1.181,.362,1.181),paint)
    part(0,Vector3(.406,1.14,0),Vector3(.541,.504,1.754),paint)
    for side in [-1,1]:
        part(0,Vector3(.416,1.182,.887*side),Vector3(.421,.213,.027),STEEL)
        for i in range(4): part(0,Vector3(.416,1.102+i*.05,.906*side),Vector3(.396,.018,.022),trim)
    # Boxed cradle, reinforcement bands and recessed end caps.
    var axis:=Vector3(cos(.398),sin(.398),0)
    var up:=Vector3(-axis.y,axis.x,0)
    var center:=Vector3(-.774,1.864,0)
    for j in [-1,1]:
        part(0,center+axis*j*.953,Vector3(.117,1.049,1.569),deep,.398)
    for z in [-.482,0,.482]:
        for y in [-.232,.232]:
            var tube:Vector3=center+up*y+Vector3(0,0,z)
            part(2,tube,Vector3(.416,2.936,.416),paint,.398-PI/2)
            for k in [-1,1]:
                part(2,tube+axis*1.428*k,Vector3(.435,.115,.435),STEEL,.398-PI/2)
                part(2,tube+axis*1.494*k,Vector3(.341,.044,.341),trim,.398-PI/2)
                part(2,tube+axis*.696*k,Vector3(.451,.071,.451),trim,.398-PI/2)
    part(3,Vector3(1.197,1.891,0),Vector3(.499,.223,.479),deep)
    part(1,Vector3(1.194,2.024,0),Vector3(.456,.364,.463),trim)
    spar(Vector3(.891,1.779,-.747),Vector3(.734,2.634,-.763),.024,STEEL)

func vehicle(kind: String, paint: Color, accent: Color):
    if kind=="air_defense":
        launcher(paint,accent)
        return
    var wheels := kind=="mechanized"
    var shade := paint.darkened(0.32)
    var trim:=paint.lightened(.146)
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
            if not groups.has(4): groups[4]=[]
            for j in range(SHOES):
                var pitch:=j*BELT/SHOES
                var rest:=Transform3D(Basis.from_scale(Vector3(.129,.094,.465)),Vector3.ZERO)
                groups[4].append([shoe_pose(pitch,side)*rest,STEEL,"track",Vector3(pitch,side,0)])
        joint = ""
        var count := 4 if wheels else 7
        var d := 0.8 if wheels else 0.52
        for j in range(count):
            var hub := Vector3(-1.56+j*3.12/(count-1),0.04+d/2,side*0.97)
            joint="wheel"
            pivot=hub
            part(2,hub,Vector3(d,0.38,d),RUBBER,0,PI/2)
            part(2,hub,Vector3(d*.766,.395,d*.766),trim,0,PI/2)
            part(2,hub,Vector3(d*.647,.401,d*.647),shade,0,PI/2)
            if wheels: tread(hub,d)
            for spoke in range(6):
                var ang := TAU*spoke/6
                joint = "wheel"
                pivot = hub
                part(0,hub+Vector3(cos(ang)*d*0.238,sin(ang)*d*0.238,side*0.207),Vector3(.048,.048,.024),STEEL)
                joint = ""
            part(2,hub,Vector3(d*0.31,0.43,d*0.31),paint,0,PI/2)
        for j in range(8):
            part(0,Vector3(-1.69+j*0.47,0.91,side*1.05),Vector3(0.45,0.26 if wheels else 0.43,0.15),[shade,paint,paint.lightened(0.1),paint][j%4])
        for j in range(7):
            var seam:=Vector3(-1.458+j*.47,.949,side*1.131)
            part(0,seam,Vector3(.017,.24 if wheels else .379,.018),RUBBER)
            part(0,seam+Vector3.UP*.068,Vector3(.107,.034,.038),trim)
        if not wheels:
            for j in range(11):
                part(0,Vector3(1.117+j*.07,.819-j*.054,side*1.146),Vector3(.061,.078,.033),STEEL,.71)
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
        house(1.061,1.119,.724,.281,.887,.699,paint)
        for side in [-1,1]:
            var hatch:=Vector3(1.055,1.413,side*.363)
            part(2,hatch,Vector3(.526,.044,.532),shade)
            part(2,hatch+Vector3.UP*.037,Vector3(.424,.048,.434),paint)
            for i in range(3):
                part(0,hatch+Vector3(.213,.082,-.144+i*.144),Vector3(.121,.117,.126),STEEL,.14)
                part(0,hatch+Vector3(.277,.081,-.144+i*.144),Vector3(.016,.061,.11),GLASS,.14)
            spar(Vector3(1.56,1.214,side*.824),Vector3(1.423,1.57,side*1.124),.034,STEEL)
            part(0,Vector3(1.413,1.57,side*1.124),Vector3(.069,.191,.124),STEEL)
            for i in range(5):
                part(0,Vector3(-1.552+i*.492,1.157,side*.932),Vector3(.228,.106,.196),shade)
            spar(Vector3(-1.759,1.233,.921*side),Vector3(.462,1.233,.921*side),.04,trim)
    else:
        # A forward driver's hatch, a shallow V of angled cheeks and rear stowage.
        for side in [-1,1]:
            for j in range(3):
                part(0,Vector3(1.216+j*.228,1.174-j*.076,.473*side),Vector3(.201,.099,.552),paint,-.315)
                part(0,Vector3(1.223+j*.228,1.227-j*.076,.473*side),Vector3(.142,.018,.426),trim,-.315)
            spar(Vector3(1.596,1.154,.753*side),Vector3(1.922,.711,.696*side),.046,STEEL)
        part(2,Vector3(1.194,1.168,0),Vector3(.446,.073,.439),shade)
        part(0,Vector3(1.344,1.227,0),Vector3(.131,.103,.294),STEEL)
        part(0,Vector3(1.419,1.245,0),Vector3(.041,.058,.252),GLASS)
    finish_shell()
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
    if not wheels:
        for side in [-1,1]:
            # Retaining straps and equipment baskets sit outside the moving shell.
            var load_pos:=center+Vector3(-.815,.078,.80*side)
            part(1,load_pos,Vector3(.716,.316,.237),Color("817859"))
            for k in range(3):
                part(0,load_pos+Vector3(-.19+k*.194,.016,.069*side),Vector3(.037,.29,.103),shade)
            spar(load_pos+Vector3(-.368,-.105,.129*side),load_pos+Vector3(.364,-.105,.129*side),.039,STEEL)
        for j in range(3):
            part(0,center+Vector3(.268+j*.188,.273,.338),Vector3(.158,.058,.342),trim,-.026)
    var roof := center+Vector3.UP*(0.42 if gun else 0.29)
    part(2,roof,Vector3(0.73,0.12,0.73),shade)
    part(0,roof+Vector3(0.12,0.12,0.19),Vector3(0.21,0.13,0.21),GLASS)
    part(2,roof+Vector3(-0.44,0.4,-0.25),Vector3(0.027,0.98,0.027),STEEL)
    var sight:=roof+Vector3(-.461,.131,.381)
    part(3,sight,Vector3(.348,.367,.308),shade)
    part(0,sight+Vector3(0,.169,0),Vector3(.349,.172,.247),paint)
    part(0,sight+Vector3(.179,.169,0),Vector3(.023,.102,.191),GLASS)
    part(0,sight+Vector3(.194,.188,0),Vector3(.017,.023,.133),Color("78afaf"))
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
    var angle := 0.468 if gun else (0.29 if wheels else 0.046)
    var axis := Vector3(cos(angle),sin(angle),0)
    joint="barrel"
    barrel_axis=axis
    var length3 := 4.07 if gun else (2.58 if wheels else 3.74)
    source=center+axis*(length3+.13)
    plume_size=.848 if wheels else 1.44
    if wheels:
        part(2,center+axis*1.471,Vector3(.082,2.38,.082),STEEL,angle-PI/2)
        part(2,center+axis*.712,Vector3(.196,.576,.196),shade,angle-PI/2)
        part(2,center+axis*2.58,Vector3(.126,.233,.126),RUBBER,angle-PI/2)
        return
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

# A folded fabric profile. Each segment follows the same hip / shoulder axis.
func garment(a:Vector3,b:Vector3,width:float,cloth:Color):
    var axis:=b-a
    var rotation:=Basis(Quaternion(Vector3.UP,axis.normalized()))
    # Taper into the joint, gather towards the knee or elbow and return at the cuff.
    for strip in [[.175,.475,1.19,0.],[.408,.213,1.03,.08],[.535,.151,1.02,.01],
            [.642,.16,.961,.064],[.731,.125,.984,.026],[.815,.14,.982,.104],
            [.905,.128,.889,.046],[.985,.124,.803,.197]]:
        var shape:=2 if strip[0]<.26 else 3
        var extent:=Vector3(width*strip[2],axis.length()*strip[1],width*strip[2]*.966)
        if not groups.has(shape): groups[shape]=[]
        groups[shape].append([Transform3D(rotation*Basis.from_scale(extent),a.lerp(b,strip[0])),cloth.darkened(strip[3]),joint,pivot])

# Loft sections in the horizontal plane. A superellipse gives the plate carrier
# flat panels with radiused corners, and the helmet a continuous curved crown.
func tailored(base:Vector3,sections:Array,ink:Color,exponent:float=1.):
    var rings:=[]
    for section in sections:
        var row:=PackedVector3Array()
        for k in range(16):
            var theta:=k*TAU/16
            var x:=cos(theta)
            var z:=sin(theta)
            row.append(base+Vector3(signf(x)*pow(absf(x),exponent)*section[1],section[0],
                signf(z)*pow(absf(z),exponent)*section[2]+section[3]))
        rings.append(row)
    shell(rings,ink,ink)

func glove(hand:Vector3,axis:Vector3,up:Vector3,cloth:Color,side:int):
    var leather:=cloth.darkened(.54)
    part(1,hand,Vector3(.112,.096,.086),leather)
    for i in range(4):
        var finger:=hand+axis*(-.034+.022*i)+Vector3(0,.002,.035)
        spar(finger-up*.026,finger+up*(.026+.005*(i%2)),.021,leather)
        part(1,finger+up*.012,Vector3(.023,.029,.021),cloth.darkened(.338))
    spar(hand-axis*.034*side+up*.036,hand+axis*.023*side+up*.054,.037,leather)

func trooper(p: Vector3, cloth: Color, accent: Color, index: int, low: bool):
    var vest := cloth.darkened(.244)
    var web := cloth.lightened(.138)
    var kneel := low and index==0
    var h := .578 if kneel else .881
    var chest := p+Vector3(0,h+.267,.163 if low else .069)
    var head := chest+Vector3(.033,.43,.117 if low else .083)
    for side in [-1,1]:
        var boot := p+Vector3(side*.214,.081,side*.187)
        var knee := p+Vector3(side*.189,.46,.126+side*.131)
        var hip := p+Vector3(side*.105,h,0)
        if kneel:
            boot.z += .197 if side==1 else -.297
            knee = p+Vector3(side*.154,.467 if side==1 else .094,.407 if side==1 else -.076)
        legs.append([hip,knee,boot+Vector3.UP*.121])
        joint = "boot"
        pivot = hip
        part(1,boot+Vector3(0,-.061,.046),Vector3(.158,.061,.296),RUBBER)
        for k in range(6):
            part(0,boot+Vector3(0,-.073,-.053+k*.041),Vector3(.126,.021,.029),RUBBER)
        part(1,boot+Vector3(0,-.008,.057),Vector3(.146,.123,.277),Color("433e34"))
        part(2,boot+Vector3.UP*.076,Vector3(.153,.174,.17),Color("49463a"))
        for j in range(3):
            part(0,boot+Vector3(0,.062+j*.033,.079),Vector3(.087,.013,.027),RUBBER)
        joint="thigh"
        garment(hip,knee,.212,cloth)
        joint="shin"
        garment(knee,boot+Vector3.UP*.121,.178,cloth.darkened(.084))
        joint="thigh"
        part(0,hip.lerp(knee,.531)+Vector3(side*.081,.004,0),Vector3(.068,.175,.157),vest)
        part(0,hip.lerp(knee,.447)+Vector3(side*.09,.014,0),Vector3(.068,.047,.161),web)
        joint="shin"
        for sign_y in [-1,1]:
            part(2,knee+Vector3(0,.068*sign_y,-.008),Vector3(.203,.029,.211),vest)
        part(1,knee,Vector3(.188,.213,.199),vest)
        part(1,knee+Vector3(0,0,.077),Vector3(.138,.154,.087),Color("474e45"))
        for y in [-.039,.039]:
            part(0,knee+Vector3(0,y,.111),Vector3(.085,.014,.015),STEEL)
        joint = ""
    joint="body"
    sway_origin=p+Vector3.UP*h
    # Pelvis, jacket, plate carrier, side belt, pack and shoulder webbing.
    tailored(chest,[[-.373,.172,.133,-.067],[-.312,.206,.157,-.054],
        [-.211,.186,.147,-.038],[.029,.212,.142,-.012],[.182,.231,.134,0],
        [.224,.172,.124,.014],[.269,.097,.089,.026]],cloth,.849)
    tailored(chest,[[-.164,.187,.156,.024],[-.122,.214,.171,.019],
        [.072,.21,.168,.026],[.171,.157,.148,.032],[.193,.132,.137,.031]],vest,.49)
    tailored(chest,[[.192,.117,.127,.022],[.235,.13,.131,.025],
        [.268,.114,.115,.029],[.319,.093,.098,.043]],cloth.darkened(.18))
    tailored(chest,[[-.169,.166,.082,-.205],[-.101,.183,.119,-.207],
        [.137,.191,.127,-.193],[.241,.146,.09,-.182]],vest,.54)
    part(2,chest+Vector3(0,.203,-.224),Vector3(.133,.368,.124),cloth,PI/2)
    tailored(chest,[[-.234,.203,.164,-.033],[-.181,.205,.168,-.029]],cloth.darkened(.507),.7)
    part(0,chest+Vector3(0,-.207,.14),Vector3(.081,.052,.023),web)
    for j in range(4):
        var y:=.023+j*.031
        part(0,chest+Vector3(0,y,.199-j*.003),Vector3(.303,.019,.011),cloth)
        for i in range(7):
            part(0,chest+Vector3(-.133+i*.044,y,.205-j*.003),Vector3(.011,.021,.006),vest)
    part(0,chest+Vector3(.011,.143,.182),Vector3(.118,.037,.016),STEEL)
    part(0,chest+Vector3(.008,.144,.194),Vector3(.082,.009,.006),cloth)
    for i in range(4):
        var pouch:=chest+Vector3(-.132+i*.088,-.078,.219)
        part(0,pouch,Vector3(.079,.137,.072),cloth)
        part(0,pouch+Vector3.UP*.05,Vector3(.084,.039,.081),web)
        part(0,pouch+Vector3(0,-.002,.037),Vector3(.017,.116,.009),vest)
    for side in [-1,1]:
        spar(chest+Vector3(.156*side,.071,.166),chest+Vector3(.127*side,.228,.106),.061,cloth)
        spar(chest+Vector3(.127*side,.228,.106),chest+Vector3(.144*side,.248,-.143),.058,cloth)
        for j in range(3):
            part(0,chest+Vector3(side*.207,-.197,-.085+.094*j),Vector3(.081,.107,.082),vest)
            part(0,chest+Vector3(side*.239,-.166,-.085+.094*j),Vector3(.025,.043,.084),cloth)
        part(0,chest+Vector3(.134*side,.113,.192),Vector3(.077,.049,.029),STEEL)
        part(0,chest+Vector3(.21*side,-.117,.019),Vector3(.064,.132,.154),cloth)
        part(0,chest+Vector3(.11*side,.006,-.293),Vector3(.032,.397,.021),web)
    part(0,chest+Vector3(-.187,.149,-.185),Vector3(.089,.178,.126),STEEL)
    spar(chest+Vector3(-.187,.21,-.193),chest+Vector3(-.258,.545,-.209),.011,STEEL)
    finish_shell()
    joint="helmet"
    neck=head-Vector3.UP*.119
    # Rim, jaw, side rails, visor and helmet mount, with a recessed eye line.
    # A close-fitting cowl beneath the helmet. Continuous brow, side rails,
    # covered mouth and folded chin guard keep the profile readable at 48 px.
    tailored(head,[[-.159,.054,.071,.042],[-.134,.087,.103,.021],
        [-.08,.104,.119,.011],[.018,.108,.116,.002],[.116,.074,.089,-.018]],cloth.darkened(.486))
    tailored(head,[[-.128,.079,.074,.062],[-.097,.102,.101,.042],
        [-.062,.105,.116,.033],[-.029,.099,.109,.024]],vest,.788)
    tailored(head,[[-.009,.141,.15,-.012],[.038,.148,.167,-.005],
        [.105,.132,.139,-.009],[.149,.093,.111,-.008],[.163,.044,.049,-.007]],cloth,.865)
    tailored(head,[[.027,.152,.166,-.004],[.045,.153,.17,-.005]],cloth.darkened(.38))
    part(0,head+Vector3(0,.084,.149),Vector3(.067,.083,.024),STEEL,.013,-.174)
    part(0,head+Vector3(0,.091,.162),Vector3(.039,.049,.016),vest)
    part(1,head+Vector3(0,-.012,.098),Vector3(.238,.083,.129),RUBBER)
    for side in [-1,1]:
        part(1,head+Vector3(side*.131,-.037,-.02),Vector3(.063,.12,.106),vest)
        part(2,head+Vector3(side*.152,-.033,-.019),Vector3(.083,.035,.074),STEEL,PI/2)
        spar(head+Vector3(side*.136,.044,-.099),head+Vector3(side*.139,.035,.077),.036,vest)
        part(1,head+Vector3(side*.054,-.011,.144),Vector3(.115,.051,.038),GLASS)
        part(1,head+Vector3(side*.051,.001,.161),Vector3(.058,.005,.008),Color("78a8b7"))
        spar(head+Vector3(side*.112,-.021,.019),head+Vector3(side*.064,-.141,.112),.021,RUBBER)
        if kneel:
            part(2,head+Vector3(side*.048,.083,.184),Vector3(.063,.107,.065),STEEL,0,PI/2)
            part(2,head+Vector3(side*.048,.083,.242),Vector3(.042,.011,.041),GLASS,0,PI/2)
    spar(head+Vector3(.134,-.056,.019),head+Vector3(.093,-.069,.162),.009,STEEL)
    part(1,head+Vector3(.086,-.069,.162),Vector3(.044,.028,.027),RUBBER)
    finish_shell()
    joint="arms"
    arm_origin=chest+Vector3(0,.177,.017)
    # Buttstock into shoulder, dominant hand at the grip and support hand forward.
    var slope := .026 if low else -.381
    var grip := chest+Vector3(.059,.203 if low else .072,.312)
    var axis := Vector3(cos(slope),sin(slope),0)
    var up := Vector3(-axis.y,axis.x,0)
    for side in [-1,1]:
        var shoulder := chest+Vector3(side*.203,.177,.017)
        var elbow := chest+Vector3(side*.301,-.014 if low else -.095,.211)
        var hand: Vector3 = grip+axis*(.186 if side>0 else -.11)-up*(.047 if side>0 else .074)+Vector3(0,0,.017)
        part(1,shoulder,Vector3(.174,.194,.19),cloth)
        garment(shoulder,elbow,.164,cloth)
        part(1,elbow,Vector3(.134,.141,.128),vest)
        garment(elbow,hand,.127,cloth.darkened(.108))
        glove(hand,axis,up,cloth,side)
        part(0,shoulder+Vector3(.081*side,-.061,.027),Vector3(.036,.095,.108),vest)
    part(0,chest+Vector3(.311,.123,.067),Vector3(.018,.046,.07),accent)
    spar(chest+Vector3(-.146,.249,.045),grip-axis*.193,.019,vest)
    spar(grip-axis*.193,chest+Vector3(-.186,-.11,.216),.017,vest)
    part(0,grip-axis*.126-up*.084,Vector3(.047,.14,.058),RUBBER,slope-.21)
    part(0,grip+axis*.023+up*.049,Vector3(.376,.017,.055),STEEL,slope)
    part(0,grip-axis*.222-up*.021,Vector3(.108,.093,.058),vest,slope)
    for k in range(5):
        part(0,grip+axis*(.093+.024*k)+up*.058,Vector3(.011,.013,.042),RUBBER,slope)
    part(0,grip,Vector3(.582,.077,.062),RUBBER,slope)
    part(0,grip-axis*.251,Vector3(.171,.079,.067),Color("494c43"),slope)
    part(0,grip-axis*.329-up*.012,Vector3(.031,.127,.079),RUBBER,slope)
    part(0,grip-axis*.243-up*.051,Vector3(.139,.025,.051),STEEL,slope+.27)
    part(0,grip-up*.099,Vector3(.069,.165,.06),STEEL,slope+.11)
    part(0,grip+axis*.196,Vector3(.188,.082,.073),Color("514e41"),slope)
    for i in range(5):
        part(0,grip+axis*(.118+.033*i)+Vector3(0,0,.036),Vector3(.016,.045,.011),RUBBER,slope)
    spar(grip+axis*.281,grip+axis*.468,.028,STEEL)
    source=grip+axis*(.596 if low else .506)
    barrel_axis=axis
    plume_size=.324
    spar(grip+axis*.443,grip+axis*(.596 if low else .506),.043,RUBBER)
    part(0,grip-axis*.038+up*.05,Vector3(.134,.039,.062),STEEL,slope)
    part(2,grip-axis*.038+up*.085,Vector3(.055,.165,.051),RUBBER,slope-PI/2)
    part(2,grip+axis*.049+up*.085,Vector3(.041,.012,.041),GLASS,slope-PI/2)
    part(2,grip-axis*.101+up*.085,Vector3(.067,.031,.067),STEEL,slope-PI/2)

# The map shares one transparent 3D render per class across all visible formations.
func prepare_piece(kind: String, marching:=false, fighting:=false):
    walking=marching
    map_piece = true
    visible = false
    inspect(kind,0,3,Color("d8bb78"),fighting)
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
    focus = Vector3(0,.68 if knee_down else .89,0) if foot else Vector3(0.49,1.07,0.17)
    if kind=="artillery": focus.y=1.32
    if kind=="air_defense": focus=Vector3(0,1.36,0)
    camera.position = focus+(Vector3(-3.68 if kind=="special_forces" else 1.18,1.87,9) if foot else Vector3(4.13,3.75,9))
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
    sheet.set_material(Finish.equipment(last[0],true,weather,root.scale.x,map_piece))
    sheet.index()
    var item := MeshInstance3D.new()
    item.mesh=sheet.commit()
    sheet=null
    root.add_child(item)
    if foot_model:
        if joint=="helmet": helmet_shell=item
        else: torso_shell=item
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
        house(.411,.316,.535,.618,.177,.713,Color("364047"))
        house(.381,.929,.382,.113,.131,.928,STEEL)
        for side in [-1,1]:
            spar(Vector3(-1.779,.291,.297*side),Vector3(1.699,.296,.307*side),.025,Color("708087"))
            for j in range(12):
                part(0,Vector3(-1.867+.295*j,.166,.401*side),Vector3(.141,.041,.027),RUBBER)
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
        for j in range(10):
            var post:=Vector3(stern+.362+j*(1.397-stern)/10.,.287,side*b*.934)
            part(2,post,Vector3(.021,.128,.021),rail)
        spar(Vector3(stern+.291,.348,side*b*.917),Vector3(1.081,.348,side*b*.934),.019,rail)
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
        spar(Vector3(-1.631,.676,side*.386),Vector3(-.156,.473,side*.454),.037,rail)
        for j in range(4):
            part(0,Vector3(.318+j*.124,.757,side*.321),Vector3(.022,.112,.042),rail)
        part(1,Vector3(.548,.943,side*.221),Vector3(.139,.164,.127),rail)
        part(0,Vector3(.46,.964,side*.308),Vector3(.142,.04,.054),Color("bb4d33") if side>0 else Color("318477"))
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
    if kind=="drone":
        scout()
        return
    var fighter := kind=="fighter"
    var metal:=Color("a2b4bd") if fighter else Color("87998d")
    var trim:=metal.darkened(.298)
    var diameter:=.57
    var sweep:=1.757 if fighter else .374
    var span:=2.099 if fighter else 2.98
    var chord:=2.413 if fighter else 1.326
    # Build continuous volumes at the nose, spine and engine bays.
    if fighter:
        fairing([[-2.644,.049,.049,.104],[-1.846,.058,.246,.183],
            [-.624,.039,.383,.244],[.33,.038,.423,.292],[1.19,.057,.285,.251],
            [1.919,.041,.206,.179],[2.207,.016,.171,.134],[2.99,-.037,.022,.023]],metal)
        fairing([[2.196,.016,.176,.147],[2.567,-.012,.113,.1],[3.013,-.036,.01,.01]],trim)
        spar(Vector3(2.962,-.035,0),Vector3(3.24,-.05,0),.025,STEEL)
    else:
        fairing([[-2.85,.043,.085,.087],[-2.017,.012,.173,.15],
            [-.654,0,.248,.265],[.926,0,.311,.302],[1.81,.007,.28,.249],
            [2.367,-.052,.209,.182],[2.702,-.091,.119,.112],[2.789,-.1,.04,.052]],metal)
        part(1,Vector3(2.625,-.094,0),Vector3(.366,.24,.266),trim)
    var canopy:=Vector3(1.316,.236,0)
    part(1,canopy,Vector3(1.232,.4,.439),Color("152d41"))
    part(1,canopy+Vector3(.103,.083,0),Vector3(.996,.287,.391),Color("456b81"))
    part(1,canopy+Vector3(.21,.13,.06),Vector3(.527,.186,.246),Color("82a5b1"))
    part(1,canopy+Vector3(-.072,.038,0),Vector3(.057,.403,.444),trim)
    for side in [-1,1]:
        var tip:=1.-sweep
        var outer:float=span*side
        if fighter:
            plate(PackedVector2Array([Vector2(1.538,0),Vector2(.525,.831*side),
                Vector2(tip,outer),Vector2(tip-.779,outer),Vector2(-1.511,0)]),.061,.157,metal)
            # Shoulder strakes blend into the swept wing.
            plate(PackedVector2Array([Vector2(1.42,.153*side),Vector2(.288,.872*side),
                Vector2(-1.756,.62*side),Vector2(-1.32,.151*side)]),.138,.127,trim.lightened(.125))
            spar(Vector3(.519,.076,.811*side),Vector3(tip,.076,outer),.039,Color("80929e"))
        else:
            plate(PackedVector2Array([Vector2(.974,0),Vector2(tip,outer),Vector2(-.194,outer),Vector2(-.457,0)]),.046,.14,metal)
            for j in range(3):
                var rack:=Vector3(.409,-.064,(1.051+j*.549)*side)
                part(0,rack,Vector3(.541,.122,.065),trim)
                part(1,rack-Vector3.UP*.132,Vector3(.831,.155,.158),Color("536054"))
        # Maintenance seams follow the swept leading edge.
        for j in range(1,4):
            var r := j*0.209
            var panel := Vector3(1.0-r*sweep-chord*(1.0-0.64*r)*0.46,0.049,side*span*r)
            panel.y=.074 if fighter else .059
            part(0,panel,Vector3(chord*(1.0-0.64*r)*0.72,0.014,0.018),trim.lightened(0.12))


        part(0,Vector3(tip-0.14,0.06,span*side),Vector3(0.47,0.078,0.091),Color("ba4431") if side>0 else Color("319a8b"))
        var fin := PackedVector2Array([Vector2(-1.537,0),Vector2(-2.399,1.227*side),Vector2(-2.927,1.227*side),Vector2(-2.603,0)])
        if side<0: fin.reverse()
        skin(fin,0.143,0.117,0.979,metal)
        var flap := PackedVector2Array([Vector2(1.0-chord*0.71,0),Vector2(tip-chord*0.21,span*side),Vector2(tip-chord*0.35,span*side),Vector2(1.0-chord,0)])
        if side<0: flap.reverse()
        skin(flap,.078,.034,1.,trim)
        var insignia := Vector3(1-sweep*0.704-chord*0.21,0.083,side*span*0.704)
        part(2,insignia,Vector3(0.209,0.035,0.209),Color("d3dee2"))
        part(2,insignia+Vector3.UP*0.022,Vector3(0.139,0.027,0.139),Color("476079"))
        if fighter:
            fairing([[-2.404,.041,.178,.184],[-1.49,.067,.271,.236],
                [-.349,.032,.302,.246],[.639,-.039,.221,.149]],metal,side*.407,14)
            part(2,Vector3(.633,-.08,side*.417),Vector3(.294,.05,.341),RUBBER,PI/2)
            for j in range(3):
                part(2,Vector3(-2.277-j*.122,.024,side*.418),Vector3(.458-j*.032,.115,.458-j*.032),STEEL if j%2==0 else trim,PI/2)
            part(2,Vector3(-2.594,.024,side*.418),Vector3(.331,.042,.331),RUBBER,PI/2)
            swept_fin(-1.69,.154,side*.484,side*.335,.89,metal)
            part(2,Vector3(-.891,.082,side*2.119),Vector3(.073,1.084,.073),Color("c7d6db"),PI/2)
        else:
            fairing([[-2.107,.267,.179,.193],[-1.889,.311,.286,.298],
                [-1.419,.303,.346,.347],[-.916,.299,.343,.351]],trim,side*.56)
            part(2,Vector3(-.902,.299,side*.56),Vector3(.667,.124,.667),metal,PI/2)
            part(2,Vector3(-.834,.299,side*.56),Vector3(.531,.04,.532),STEEL,PI/2)
            part(1,Vector3(-.801,.299,side*.56),Vector3(.174,.158,.157),trim)
            swept_fin(-2.277,.138,side*.985,side*.103,.716,metal)

func swept_fin(x:float,y:float,z:float,cant:float,height:float,ink:Color):
    var plan:=PackedVector2Array([Vector2(x-.697,z-.055),Vector2(x+.286,z-.043),
        Vector2(x+.286,z+.043),Vector2(x-.697,z+.055)])
    plate(plan,y+height,height,ink,.429,Vector2(-.414,cant))
    spar(Vector3(x-.816,y+height,z+cant),Vector3(x-.403,y+height,z+cant),.047,ink.darkened(.341))

func scout():
    var pale:=Color("b0c0c2")
    var grey:=Color("64777d")
    fairing([[-2.274,.081,.073,.094],[-1.636,.094,.133,.134],
        [.526,.043,.209,.221],[1.466,.072,.263,.289],[1.814,.031,.223,.247],[2.037,-.041,.081,.095]],pale)
    for side in [-1,1]:
        var tip:float=3.219*side
        plate(PackedVector2Array([Vector2(.461,0),Vector2(.106,tip),Vector2(-.148,tip),Vector2(-.436,0)]),.111,.082,pale)
        spar(Vector3(-.307,.121,.421*side),Vector3(-.138,.121,tip),.047,grey)
        spar(Vector3(.108,.103,tip),Vector3(-.108,.242,tip+.104*side),.077,grey)
        swept_fin(-1.677,.079,side*.074,.901*side,.594,pale)
    part(2,Vector3(-2.351,.076,0),Vector3(.113,.26,.113),STEEL,PI/2)
    for j in range(3):
        var angle:=j*TAU/3.
        spar(Vector3(-2.441,.076,0),Vector3(-2.441,.076+sin(angle)*.701,cos(angle)*.701),.079,STEEL)
    part(1,Vector3(1.491,-.214,0),Vector3(.481,.451,.441),grey)
    part(1,Vector3(1.624,-.252,.054),Vector3(.244,.256,.328),GLASS)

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
    for j in range(3):
        part(2,Vector3(-.391+.524*j,.341,0),Vector3(.133,.022,.133),edge)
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
        for line in range(3):
            spar(Vector3(.432-line*.071,.423,(1.164+.036*line)*side),Vector3(-.432-line*.052,.423,3.065*side),.019,trim)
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
