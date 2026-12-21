extends RefCounted
# An illustrative province portrait. Blocks have stable addresses so new
# development fills gaps without shuffling the streets of an existing town.
enum { BLOCK, ROUND, GABLE, DOME, SPIRE, LAMP, TREE, WATER, TRAFFIC, HEADLIGHT, BOATS, POOL, BEAM }
const Finish=preload("res://scripts/Finish.gd")
var water:ShaderMaterial
var weather:=0
var car_center:=0.
var moving:=[]
const POOL_SHADER=preload("res://scripts/Pool.gdshader")
var batches := {}
var rng := RandomNumberGenerator.new()
var style: String
var capital: bool
var dry: bool
var night: bool
var industry: int
var damage: int
var lights: int
var coast: bool
var level: int
var accent: Color
var site: int
var clay := Color("ad593c")
var shade := Color("354657")
var stone := Color("dfd2b9")
var slate := Color("46576a")
var glass := Color("42788a")
var glow := Color("ffca79")
var bronze := Color("46817e")
var curb := Color("b6ad9b")

func build(actor, context: Array, location: int, density: int, tint: Color, coastal: bool):
    weather=actor.weather
    style=context[0]
    capital=context[1]
    dry=context[2]
    industry=context[3]
    damage=context[4]
    night=context[5]
    lights=context[6]
    coast=coastal
    level=density
    site=location
    accent=tint
    rng.seed=site*7919
    var env: Environment=actor.camera.environment
    env.ambient_light_energy=.56 if night else .51
    env.ambient_light_color=Color("738ac8") if night else Color("c1d1e0")
    env.background_color=Color("23314a") if night else Color("94b8c2")
    for light in actor.camera.get_parent().get_children():
        if light is DirectionalLight3D:
            var key: bool=light.shadow_enabled
            light.light_color=Color("86a3dc") if night else (Color("ffdfb2") if key else Color("aad5ff"))
            light.light_energy=(.38 if key else .21) if night else (.83 if key else .28)
            if weather==1:
                light.light_energy*=.83
                if not night: light.light_color=Color("d4e3ec")
            if key:
                light.rotation_degrees=Vector3(-43,38,0)
                light.directional_shadow_max_distance=36
    actor.camera.size=6.3 if level>2 else 5.15
    actor.focus=Vector3(0,.84 if level>2 else .49,0)
    actor.frame()
    if style=="Columns": stone=Color("f1cf9d")
    if dry: stone=Color("e1bf8f")
    var earth := Color("ae9163") if dry else (Color("536844") if level<3 else Color("878a75"))
    box(0,-.22,-5.05 if coast else -1,38,.4,14.6 if coast else 27,earth)
    if coast: waterfront()
    for row in range(-5,3 if not coast else 1):
        var z:=row*1.91
        road(0,z+1.,false,row==0)
        for col in range(-5,6):
            var x:=col*2.17
            if row==-5: road(x+1.085,-2.43,true,col==-1)
            rng.seed=site*997+(row+6)*143+col*7
            if row==0 and col==0 and capital:
                civic()
                continue
            var west:=site%2==0
            var industrial_lot:bool=col==((-2 if west else 2) if capital else -1)
            if row==0 and industrial_lot and industry==2:
                works(x,z)
                continue
            var park:=rng.randf()>.49+level*.069
            if row>0 and abs(col)<3: park=(row==1 and col in [-1,0,1]) or park
            if park:
                garden(x,z)
                continue
            box(x,.003,z,1.84,.046,1.54,curb,BLOCK,4)
            var lots:=2 if row>0 or level<3 or rng.randf()<.37 else 3
            for slot in range(lots):
                rng.seed=site*1307+(row+6)*193+(col+6)*17+slot
                var xx:=x+(slot-(lots-1)*.5)*(1.69/lots)
                var tall: bool=level>=4 and row<0 and row>=-3 and abs(col)<3 and rng.randf()<.063*level and style!="Columns"
                var h:=rng.randf_range(.32,.61)+level*rng.randf_range(.032,.137)
                if tall: h+=rng.randf_range(.38,.31*level)
                if row>0: h*=.32
                if row==0 and abs(col)<2: h*=.78
                var ruined:=rng.randf()<damage*.122
                if ruined: h*=.37
                address(xx,z+rng.randf_range(-.25,.15),1.52/lots,h,tall,ruined)
            for k in range(3):
                tree(x-.69+k*.68,z+.58)
    rng.seed=site*179
    for i in range(27 if level>=4 else 8):
        var xx:=rng.randf_range(-8,8)
        # Keep vehicles in separate lanes with stable spacing and opposite headings.
        var heading:=1 if i%2==0 else -1
        car_center=-8.+floori(i*.5)*1.15+fposmod(xx,.42)
        car(car_center,1.+.092*heading,heading)
        if i%3==0: lamp(-8.+i*.64,1.28)
    flush(actor.root)
    actor.city_scene=self

func animate(t:float):
    if water: water.set_shader_parameter("seconds",fposmod(t,1000.))
    # Rigid groups must wrap as a whole. This keeps the headlights and
    # rear window attached even when a vehicle crosses the portrait seam.
    var hulls:=[]
    if water:
        for x in [1.41,4.269]:
            var origin:=Vector3(x,-.08,3.131)
            var phase:float=t*1.74+x
            var sway:=Basis(Vector3.RIGHT,.046*sin(phase*.81))*Basis(Vector3.BACK,.016*sin(phase))
            hulls.append(Transform3D(sway,origin-sway*origin+Vector3.UP*.014*sin(phase)))
    for record in moving:
        var mm:MultiMesh=record[0]
        var base:Transform3D=record[2]
        if record[3]==BOATS:
            base=hulls[0 if base.origin.x<2.85 else 1]*base
        else:
            var speed:=.414 if base.origin.z>1. else -.523
            var center:float=record[4]
            base.origin.x+=fposmod(center+8.+t*speed,16.)-8.-center
        mm.set_instance_transform(record[1],base)


func add(kind:int,pos:Vector3,extent:Vector3,ink:Color,rot:=Vector3.ZERO,finish:=0):
    if not batches.has(kind): batches[kind]=[]
    batches[kind].append([Transform3D(Basis.from_euler(rot)*Basis.from_scale(extent),pos),ink,finish,car_center])

func box(x:float,y:float,z:float,w:float,h:float,d:float,ink:Color,kind:=BLOCK,finish:=0):
    add(kind,Vector3(x,y,z),Vector3(w,h,d),ink,Vector3.ZERO,finish)

func flush(parent:Node3D):
    for kind in batches:
        var shape:PrimitiveMesh
        match kind:
            ROUND,SPIRE:
                var tube:=CylinderMesh.new()
                tube.height=1.
                tube.bottom_radius=.5
                tube.top_radius=0. if kind==SPIRE else .5
                tube.radial_segments=12
                shape=tube
            DOME,TREE:
                var ball:=SphereMesh.new()
                ball.radial_segments=12 if kind==DOME else 7
                ball.rings=5 if kind==DOME else 3
                shape=ball
            GABLE: shape=PrismMesh.new()
            POOL,BEAM: shape=PlaneMesh.new()
            _: shape=BoxMesh.new()
        if kind in [POOL,BEAM]:
            var pool:=ShaderMaterial.new()
            pool.shader=POOL_SHADER
            shape.material=pool
        elif kind==WATER:
            water=Finish.make(Finish.TIDE)
            water.set_shader_parameter("night",night)
            water.set_shader_parameter("weather",weather)
            water.set_shader_parameter("lights",lights/3.)
            shape.material=water
        elif kind in [LAMP,HEADLIGHT]:
            var lamp_mat:=StandardMaterial3D.new()
            lamp_mat.vertex_color_use_as_albedo=true
            lamp_mat.vertex_color_is_srgb=true
            lamp_mat.shading_mode=BaseMaterial3D.SHADING_MODE_UNSHADED
            shape.material=lamp_mat
        else:
            var mat:=Finish.make(Finish.DISTRICT)
            mat.set_shader_parameter("night",night)
            mat.set_shader_parameter("weather",weather)
            mat.set_shader_parameter("light_level",lights/3.)
            shape.material=mat
        var mm:=MultiMesh.new()
        mm.transform_format=MultiMesh.TRANSFORM_3D
        mm.use_colors=true
        mm.use_custom_data=true
        mm.mesh=shape
        mm.instance_count=batches[kind].size()
        for i in range(mm.instance_count):
            mm.set_instance_transform(i,batches[kind][i][0])
            mm.set_instance_color(i,batches[kind][i][1])
            var finish:int=batches[kind][i][2]
            if kind==TREE: finish=5
            if kind==GABLE: finish=2
            mm.set_instance_custom_data(i,Color(0,0,0,finish))
            if kind in [TRAFFIC,HEADLIGHT,BOATS,BEAM]:
                moving.append([mm,i,batches[kind][i][0],kind,batches[kind][i][3]])
        var node:=MultiMeshInstance3D.new()
        node.multimesh=mm
        if kind in [LAMP,WATER,HEADLIGHT,POOL,BEAM]: node.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
        parent.add_child(node)
    batches.clear()

func road(x:float,z:float,vertical:bool,major:bool):
    var width:=.44 if major else .276
    var asphalt:=Color("42484b")
    if vertical:
        box(x,-.008,-4.4 if coast else z,width,.022,10.8 if coast else 21,asphalt,BLOCK,4)
    else:
        box(x,-.005,z,26,.022,width,asphalt,BLOCK,4)
        if major:
            for i in range(72):
                box(-10+i*.29,.013,z,.135,.008,.018,Color("ecd39e"))
            for j in range(-4,5):
                for k in range(5):
                    box(j*2.17+.823,.014,z-.16+.08*k,.105,.009,.034,stone)

func car(x:float,z:float,heading:int):
    box(x,.051,z,.184,.081,.084,[clay,slate,stone,shade,Color("c3a449")][rng.randi()%5],TRAFFIC)
    box(x-.011*heading,.104,z,.104,.043,.077,shade,TRAFFIC,3)
    if night and lights>0:
        box(x+.093*heading,.062,z,.012,.03,.059,Color("ffe7b4"),HEADLIGHT)
        box(x-.093*heading,.061,z,.012,.026,.057,Color("ef5138"),HEADLIGHT)
        box(x+.189*heading,.021,z,.21,.1,.083,Color("a89b7c"),BEAM)

func tree(x:float,z:float):
    var h:=rng.randf_range(.21,.48)
    box(x,h*.34,z,.036,h*.68,.037,Color("594335"))
    var green:Color=[Color("415331"),Color("273829"),Color("545f2c"),Color("354c33")][rng.randi()%4]
    if dry:
        for i in range(4):
            add(TREE,Vector3(x,h*.74,z),Vector3(.32,.059,.098),green,Vector3(0,.82*i,.22))
    else:
        var width:=h*(.4 if style=="Columns" else .73)
        box(x,h*.76,z,width,h*.94,width,green,TREE)
        box(x-.046,h*.94,z+.02,width*.69,h*.61,width*.7,green.lightened(.09),TREE)

func garden(x:float,z:float):
    box(x,0,z,1.79,.023,1.51,Color("c0a171") if dry else Color("617044"))
    if level>2:
        add(BLOCK,Vector3(x,.015,z),Vector3(1.674,.011,.071),curb,Vector3(0,rng.randf_range(-.48,.48),0))
        if rng.randf()<.48: box(x,.015,z,.081,.011,1.47,curb)
    for k in range(8 if dry else 14):
        tree(x+rng.randf_range(-.8,.8),z+rng.randf_range(-.64,.64))

func lamp(x:float,z:float):
    box(x,.169,z,.018,.343,.018,shade)
    box(x,.358,z,.056,.064,.056,glow,LAMP if night and lights else BLOCK)
    if night and lights:
        box(x,.059 if z>1.5 else .027,z,.57,.1,.316,Color("df9c57"),POOL)

func address(x:float,z:float,w:float,h:float,tall:bool,ruined:bool):
    var facade:Color=[stone,Color("c3b7a8"),Color("d8cfb8"),Color("bb8e71")][rng.randi()%4]
    if dry: facade=stone.darkened(rng.randf_range(0,.22))
    var roof:=clay if style in ["Columns","Pagoda"] else slate
    if tall: facade=glass.lerp(slate,rng.randf_range(0,.66))
    if ruined:
        facade=Color("534c47")
        tall=false
    var depth:=rng.randf_range(.64,.93)
    if tall: facade=facade.lerp(Color("3c414f"),rng.randf_range(0,.33))
    elif style=="Spire": facade=facade.lerp(Color("984b37"),.32)
    elif style=="Columns": facade=facade.lerp(Color("d4945e"),.27)
    elif style=="Tower" and level<3: facade=facade.lerp(Color("ae6446"),.4)
    box(x+.044,.032,z-.061,w+.105,.012,depth+.142,Color("605e55"))
    box(x,h*.5,z,w,h,depth,facade,BLOCK,3 if tall else 1)
    box(x,.072,z,w+.034,.135,depth+.032,facade.darkened(.32))
    var floors:=maxi(1,int(h/.181))
    var step:=h/floors
    for j in range(floors):
        var y:=(j+.56)*step
        var window_roll:=rng.randf()
        var lit:=night and not ruined and window_roll<.173*lights
        var warmth:=glow.lerp(Color("eff9ff"),.566 if window_roll<.149 else .08)
        var pane:=warmth if lit else (Color("7397a3") if tall else shade)
        var kind:=LAMP if lit else BLOCK
        if tall:
            box(x,y,z,w+.017,step*.32,depth+.017,facade.lightened(.26),BLOCK,3)
            if lit:
                var offset:=fposmod(x*2.9+j*.617,.62)-.31
                box(x+w*offset,y+.038,z+depth*.506,w*.336,.043,.019,pane,kind,3)
                box(x+w*.504,y+.038,z+offset*depth,.021,.043,.145,pane,kind,3)
        else:
            for k in [-1,0,1]:
                var on:=lit and fposmod(window_roll*51.+k*.327,1.)>.281
                box(x+k*w*.296,y,z+depth*.5,w*.142,minf(step*.56,.101),.019,pane if on else shade,LAMP if on else BLOCK,3)
            for k in [-1,1]:
                box(x+w*.501,y,z+k*.21,.019,minf(.107,step*.46),.121,pane,kind,3)
    if absf(x)<6.2 and z>-4.2 and not ruined:
        # Lintels, railings, shopfronts and shades are confined to the
        # foreground. The architectural choice never consumes the lot RNG.
        var variant:=posmod(floori((x+z)*19.7)+site,5)
        var street:=z+depth*.5
        if tall:
            for side in [-1,0,1]:
                box(x+side*w*.31,h*.5,street+.012,.013,h,.028,curb.darkened(.25))
            box(x+.03,h+.36,z-.074,.12,.076,.193,slate)
        elif h>.41:
            if variant in [1,2,3]:
                var awning:Color=[clay,bronze,slate][variant-1]
                add(BLOCK,Vector3(x,.212,street+.068),Vector3(w*.87,.024,.129),awning,Vector3(.216,0,0))
                box(x,.188,street+.128,w*.89,.022,.015,awning.lightened(.16))
            if variant in [0,3,4] and h>.58:
                for story in range(1,floors,2):
                    var floor_y:=step*story
                    box(x,floor_y,street+.05,w*.83,.018,.107,stone.darkened(.13))
                    box(x,floor_y+.073,street+.101,w*.83,.012,.012,slate)
                    for k in [-1,0,1]:
                        box(x+k*w*.393,floor_y+.039,street+.099,.011,.074,.011,slate)
            if variant==4:
                box(x-w*.253,h+.074,z+.132,.104,.19,.127,stone.darkened(.21))
    if not tall:
        box(x,.107,z+depth*.515,.092,.165,.035,shade)
        if h>.81 and (absf(x)>=6.2 or z<=-4.2):
            for k in range(1,floors,2):
                box(x,k*step,z+depth*.525,w*.93,.027,.088,facade.lightened(.1))
    box(x,h,z,w+.039,.049,depth+.04,facade.lightened(.13))
    if ruined:
        box(x-.15,h+.085,z,.087,.204,depth*.81,shade)
        return
    if tall:
        for side in [-1,1]:
            box(x+w*.47*side,h*.5,z+depth*.5,.036,h,.027,curb)
        box(x,h+.11,z,w*.76,.213,depth*.77,facade)
        box(x,h+.261,z,w*.43,.134,depth*.38,shade)
        if rng.randf()<.38:
            box(x,h+.508,z,.024,.55,.024,shade)
            box(x,h+.788,z,.048,.054,.048,Color("fc7441"),LAMP)
    elif dry or (style in ["Capitol","Tower"] and h>.58) or h>1.22:
        box(x,h+.064,z,w*.947,.057,depth*.951,facade.darkened(.18))
        box(x+.074,h+.132,z-.11,w*.38,.104,depth*.31,curb)
        if dry: box(x-.088,h+.156,z+.129,.131,.152,.131,shade,ROUND)
    else:
        box(x,h+.126,z,w+.067,.243,depth+.057,roof.darkened(rng.randf_range(0,.23)),GABLE)
        box(x-.108,h+.206,z-.132,.063,.244,.083,facade)

func civic():
    # A civic square and a regional architectural motif, not a real landmark.
    box(0,.036,0,1.874,.118,1.53,stone)
    for j in range(3): box(0,.11+j*.061,.391,1.38-j*.11,.065,.391-j*.049,curb)
    box(0,.454,-.134,1.39,.737,.823,stone)
    if style=="Capitol":
        for side in [-1,1]:
            box(side*.74,.336,-.148,.43,.526,.647,stone)
            box(side*.74,.632,-.148,.441,.077,.684,slate)
            for k in range(3):
                box(side*(.701+k*.096),.378,.183,.059,.209,.036,shade)
    for i in range(7):
        var x:float=(i-3)*.189
        box(x,.484,.294,.117,.436,.047,glow if night and lights else shade,LAMP if night and lights else BLOCK)
        box(x+.091,.484,.322,.046,.576,.056,stone.lightened(.24))
    if night and lights: box(0,.277,.468,.856,.1,.24,Color("ffba77"),POOL)
    box(0,.825,-.096,1.54,.091,.945,stone.lightened(.21))
    match style:
        "Pagoda":
            for j in range(4):
                var w:=1.53-.283*j
                var y:=.89+j*.384
                box(0,y,-.08,w*.729,.382,w*.478,Color("a44831"))
                for k in range(-2,3):
                    box(k*w*.114,y+.093,w*.24-.08,w*.061,.119,.021,glow if night and lights else shade,LAMP if night and lights else BLOCK)
                box(0,y+.202,-.08,w,.076,w*.71,bronze)
                box(0,y+.301,-.08,w*.952,.179,w*.67,slate,GABLE)
                for s in [-1,1]:
                    add(BLOCK,Vector3(s*w*.472,y+.222,-.08),Vector3(.124,.068,w*.72),bronze,Vector3(0,0,s*.41))
            box(0,2.567,-.08,.088,.55,.088,glow,SPIRE)
        "Spire":
            box(0,1.001,-.107,1.543,.311,.877,slate,GABLE)
            box(.351,1.321,-.006,.447,1.007,.466,stone)
            add(ROUND,Vector3(.351,1.519,.238),Vector3(.275,.041,.275),shade,Vector3(PI/2,0,0))
            add(ROUND,Vector3(.351,1.519,.268),Vector3(.211,.041,.211),glow,Vector3(PI/2,0,0))
            box(.351,2.246,-.006,.683,.943,.683,bronze,SPIRE)
        "Tower":
            box(0,1.432,-.186,.224,1.63,.224,stone,ROUND)
            box(0,1.994,-.186,.834,.278,.834,glass,ROUND)
            box(0,2.494,-.186,.169,1.262,.169,shade,SPIRE)
        _:
            box(0,1.021,-.13,.76,.42,.76,stone,ROUND)
            box(0,1.211,-.13,.871,.079,.871,curb,ROUND)
            box(0,1.261,-.13,.823,.797,.823,Color("8698a4") if style=="Capitol" else bronze,DOME)
            for step in range(12):
                var angle:=TAU*step/12
                box(.368*sin(angle),1.059,-.13+.368*cos(angle),.068,.192,.061,shade)
            box(0,1.721,-.13,.112,.241,.112,stone,ROUND)
            box(0,1.89,-.13,.073,.164,.073,glow,SPIRE)
            if style=="Minarets":
                for x in [-.653,.653]:
                    box(x,.953,-.45,.151,1.93,.151,stone,ROUND)
                    box(x,1.659,-.45,.261,.143,.261,stone,ROUND)
                    box(x,2.061,-.45,.19,.34,.19,bronze,SPIRE)
    for x in [-.763,.763]:
        tree(x,.526)
        lamp(x*.745,.625)
    box(-.662,.964,.358,.023,1.567,.023,shade)
    box(-.507,1.661,.358,.296,.149,.018,accent)

func works(x:float,z:float):
    box(x,.022,z,1.861,.08,1.47,curb)
    box(x,.321,z,1.651,.624,1.12,Color("93523d"))
    for j in range(4):
        box(x-.618+j*.412,.716,z,.421,.223,1.158,slate,GABLE)
        box(x-.618+j*.412,.461,z+.562,.321,.159,.037,glass)
    for j in range(2):
        var sx:=x-.523+.413*j
        box(sx,1.017,z-.388,.177,2.033,.177,clay,ROUND)
        for k in range(2): box(sx,1.702+k*.228,z-.388,.18,.106,.18,stone,ROUND)

func waterfront():
    box(0,-.181,6.89,38,.067,9.89,Color.WHITE,WATER)
    box(0,-.061,1.844,30,.217,.873,Color("988979"),BLOCK,4)
    box(0,.037,2.253,30,.081,.062,stone)
    for i in range(27):
        var x:float=-9+i*.688
        box(x,.1,2.178,.051,.145,.056,shade)
        if i%2==0: tree(x,1.639)
        if i%3==0: lamp(x,1.937)
    if level>=4:
        for j in range(2):
            var x:float=-3.45+j*1.287
            box(x,-.048,3.064,.643,.157,1.781,slate)
            box(x,.119,3.837,.703,.121,.074,stone)
            box(x,.542,2.68,.111,1.184,.111,Color("d68a35"))
            add(BLOCK,Vector3(x,1.168,3.089),Vector3(.089,.095,1.451),glow,Vector3(-.183,0,0))
            box(x,.934,3.718,.014,.657,.018,shade)
            for k in range(3):
                box(x,.141,2.949+k*.278,.47,.193,.224,[clay,glass,curb][k])
    for x in [1.41,4.269]:
        box(x,-.129,3.131,1.753,.066,.438,Color("11303e"),BOATS)
        box(x,-.031,3.131,1.658,.222,.367,shade,BOATS)
        box(x,.114,3.131,1.417,.079,.347,stone,BOATS)
        box(x-.376,.249,3.131,.504,.246,.313,stone,BOATS)
        box(x-.376,.291,3.131,.52,.071,.326,glass,BOATS)
        box(x-.382,.462,3.131,.034,.256,.034,slate,BOATS)
        box(x+.288,.206,3.131,.578,.178,.304,clay,BOATS)
