extends RefCounted
const Finish=preload("res://scripts/Finish.gd")
# One static vertex-painted mesh for the inspection ground. No per-frame noise.
var mesh := SurfaceTool.new()
var next_index:=0
# Bounded and shared with the expanded view, released with the inspector.
var cached:Dictionary={}
var rng := RandomNumberGenerator.new()
var earth: Color
var turf: Color
var scale: float
var mounted: bool
var contested:=false
var noise := FastNoiseLite.new()

func tri(a:Vector3,b:Vector3,c:Vector3,color:Color):
    # The far berm fades toward the same cool horizon as the camera backdrop.
    var depth:=-(a.z*.88+a.x*.39)/scale
    var mist:=smoothstep(.74,4.3,depth)
    var distant:=Color("91a69f").lerp(Color("c6cec2"),smoothstep(2.9,4.35,depth))
    mesh.set_color(color.lerp(distant,mist*.87))
    mesh.set_normal(Vector3.UP)
    mesh.add_vertex(a)
    mesh.add_vertex(b)
    mesh.add_vertex(c)
    mesh.add_index(next_index)
    mesh.add_index(next_index+1)
    mesh.add_index(next_index+2)
    next_index+=3

func vertex(x:float,z:float)->Vector3:
    var relief:=smoothstep(1.18,3.5,Vector2(x,z).length())
    var y:=-.008+relief*(.284+noise.get_noise_2d(x,z)*.247)
    if contested:
        # Two low banks with a broken crest and a gap behind the subject.
        var soil:=noise.get_noise_2d(2.7*x,z)
        var cut:=absf(z+1.68+.196*sin(x*2.14)+.169*soil)
        y+=(1.-smoothstep(.034,.528,cut))*(.157+.125*soil)*smoothstep(.11,.83,absf(x-.34))
    return Vector3(x,y,z)*scale

func build(parent:Node3D,location:int,large:bool,battle:bool,terrain:String)->ShaderMaterial:
    var variant:=posmod(location,2)
    var key:=variant+2*int(large)+4*int(battle)+8*int(terrain=="Desert")
    if not cached.has(key):
        if cached.size()>=4: cached.erase(cached.keys()[0])
        cached[key]=make_mesh(variant,large,battle,terrain)
    var item:=MeshInstance3D.new()
    item.mesh=cached[key]
    item.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    # Geometry stays shared. A moving inspector and its snapshot must never
    # write to the same contact uniforms.
    var finish:=cached[key].surface_get_material(0).duplicate() as ShaderMaterial
    item.material_override=finish
    parent.add_child(item)
    return finish

func make_mesh(location:int,large:bool,battle:bool,terrain:String)->ArrayMesh:
    mounted=large
    contested=battle
    scale=2.06 if large else 1.
    rng.seed=location+328
    noise.seed=location+251
    noise.frequency=.72
    earth=Color("9d7853") if battle else Color("96856c")
    turf=Color("79795a")
    if terrain=="Desert":
        turf=Color("ac885b")
        earth=Color("c3a072")
    mesh.begin(Mesh.PRIMITIVE_TRIANGLES)
    # Low sloping berms, a muted worn lane and contact shading.
    # Evaluate every vertex once, share it among neighboring triangles.
    mesh.set_normal(Vector3.UP)
    const WIDTH:=87
    for row in range(95):
        for col in range(WIDTH):
            var v:=vertex(col*.137-5.96,row*.137-6.65)
            mesh.set_color(ground(v))
            mesh.add_vertex(v)
            if row>0 and col>0:
                var a:=next_index-WIDTH-1
                mesh.add_index(a)
                mesh.add_index(next_index)
                mesh.add_index(a+1)
                mesh.add_index(a)
                mesh.add_index(next_index-1)
                mesh.add_index(next_index)
            next_index+=1
    for i in range(690):
        var x:=rng.randf_range(-4.8,4.8)
        var z:=rng.randf_range(-4.8,2.96)
        var p:=vertex(x,z)
        var visible:=absf(z)>.94 or absf(x)>1.59
        if visible:
            var height:=rng.randf_range(.023,.111)*scale
            var green:=turf.lerp(Color("c4a56c"),rng.randf_range(.024,.57))
            if z< -1.46:
                height*=1.08
                green=green.lerp(Color("374a36"),.42)
            for blade in range(7):
                var a:=p+Vector3(rng.randf_range(-.055,.055),-.009,rng.randf_range(-.066,.066))*scale
                var tip:=a+Vector3(rng.randf_range(-.44,.54),rng.randf_range(.42,1.14),rng.randf_range(-.32,.32))*height
                tri(a,tip,a+Vector3.RIGHT*height*.087,green.darkened(rng.randf_range(0,.31)))
        else:
            var w:=rng.randf_range(.007,.037)*scale
            tri(p,p+Vector3(.45,.47,-.41)*w,p+Vector3.RIGHT*w,earth.darkened(rng.randf_range(.1,.47)))
    var mat:=Finish.make(Finish.LAND)
    mat.set_shader_parameter("span",scale)
    mesh.set_material(mat)
    return mesh.commit()

func ground(p:Vector3)->Color:
    var x:=p.x/scale
    var z:=p.z/scale
    var patch:=noise.get_noise_2d(x*.94,z*.89)
    var dist:=absf(z+patch*.26)
    var ink:=earth.lerp(turf,smoothstep(.43,1.03,dist))
    var shadow:=Vector2(x*(.65 if mounted else 1.6),z).length()
    ink=ink.darkened(.48*(1.-smoothstep(.066,.66,shadow)))
    ink=ink.darkened(.033+noise.get_noise_2d(13*x,13*z)*.063+patch*.14)
    if mounted and absf(dist-.45)<.085: ink=ink.darkened(.13)
    if contested:
        var disturbed:=1.-smoothstep(.21,.68,absf(z+1.68+.196*sin(x*2.14)))
        ink=ink.lerp(earth.darkened(.27-.18*patch),disturbed*.84)
    var depth:=-(z*.88+x*.39)
    var distant:=Color("91a69f").lerp(Color("c6cec2"),smoothstep(2.9,4.35,depth))
    return ink.lerp(distant,smoothstep(.74,4.3,depth)*.87)
