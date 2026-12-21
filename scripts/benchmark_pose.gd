extends SceneTree
# Microbenchmark only. Time script evaluation + submission, excluding rendering.
func _initialize():
    call_deferred("probe")

func probe():
    var scene:=load("res://scenes/Inspection.tscn") as PackedScene
    for kind in ["infantry","armor","mechanized","air_defense","artillery"]:
        var actor=scene.instantiate()
        root.add_child(actor)
        actor.prepare_piece(kind,true,false)
        var samples:=[]
        for j in range(13):
            var start:=Time.get_ticks_usec()
            for i in range(160): actor.motion((j*160+i)/60.,false)
            var elapsed:=(Time.get_ticks_usec()-start)/160.
            if j>0: samples.append(elapsed)
        samples.sort()
        print(kind," ",snappedf((samples[5]+samples[6])*.5,.1)," us / class / update")
        actor.free()
    quit()
