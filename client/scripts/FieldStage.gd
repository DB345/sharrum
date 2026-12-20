extends RefCounted
# One static vertex-painted mesh for the inspection ground. No per-frame noise.
var mesh := SurfaceTool.new()
var rng := RandomNumberGenerator.new()
var earth: Color
var turf: Color
var scale: float
var mounted: bool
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

func vertex(x:float,z:float)->Vector3:
    var relief:=smoothstep(1.18,3.5,Vector2(x,z).length())
    return Vector3(x,-.008+relief*(.284+noise.get_noise_2d(x,z)*.247),z)*scale

func build(parent:Node3D,location:int,large:bool,battle:bool,terrain:String):
    mounted=large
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
    for row in range(94):
        var z:float=row*.137-6.65
        for col in range(86):
            var x:float=col*.137-5.96
            var a:=vertex(x,z)
            var b:=vertex(x+.137,z)
            var c:=vertex(x+.137,z+.137)
            var d:=vertex(x,z+.137)
            var ca:=ground(a)
            var cb:=ground(b)
            var cc:=ground(c)
            var cd:=ground(d)
            mesh.set_normal(Vector3.UP)
            for v in [[a,ca],[c,cc],[b,cb],[a,ca],[d,cd],[c,cc]]:
                mesh.set_color(v[1])
                mesh.add_vertex(v[0])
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
    var mat:=StandardMaterial3D.new()
    mat.vertex_color_use_as_albedo=true
    mat.vertex_color_is_srgb=true
    mat.roughness=1.
    mat.shading_mode=BaseMaterial3D.SHADING_MODE_UNSHADED
    mat.cull_mode=BaseMaterial3D.CULL_DISABLED
    mesh.set_material(mat)
    mesh.index()
    var item:=MeshInstance3D.new()
    item.mesh=mesh.commit()
    item.cast_shadow=GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
    parent.add_child(item)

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
    var depth:=-(z*.88+x*.39)
    var distant:=Color("91a69f").lerp(Color("c6cec2"),smoothstep(2.9,4.35,depth))
    return ink.lerp(distant,smoothstep(.74,4.3,depth)*.87)
