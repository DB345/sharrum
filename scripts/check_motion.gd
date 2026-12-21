extends SceneTree
# Test production pose paths without requiring a campaign, display or performance timer.
const KINDS:=["infantry","special_forces","armor","mechanized","air_defense","artillery",
    "air/fighter","air/bomber","air/transport","air/cas","air/drone","sea/destroyer",
    "sea/patrol","sea/carrier","sea/submarine","sea/transport"]
var failed:=false
func _initialize():
    call_deferred("test")

func check(ok:bool,reason:String):
    if not ok and not failed:
        push_error(reason)
        failed=true

func test():
    var scene:=load("res://scenes/Inspection.tscn") as PackedScene
    for kind in KINDS:
        var actor=scene.instantiate()
        root.add_child(actor)
        actor.prepare_piece(kind,true,false)
        check(actor.root.get_child_count()>0,kind+" is empty")
        if kind.contains("/"):
            actor.free()
            continue
        var start:=[]
        for j in actor.joints: start.append(j[0].get_instance_transform(j[1]))
        for i in range(121):
            actor.motion(i/60.,false)
            for j in actor.joints:
                var tr:Transform3D=j[0].get_instance_transform(j[1])
                check(tr.is_finite() and tr.origin.length()<6.,kind+" invalid joint "+str(j[3]))
        actor.motion(0.,false,0.,0.)
        for i in range(start.size()):
            var j=actor.joints[i]
            var current:Transform3D=j[0].get_instance_transform(j[1])
            if j[3]!="turret" and j[3]!="barrel":
                check(current.origin.distance_to(start[i].origin)<.0001,kind+" failed to return to rest")
        if kind=="infantry":
            for leg in actor.legs:
                var prev:Vector3=leg[2]
                for i in range(121):
                    var pose=actor.step_leg(leg,i/120.,Transform3D.IDENTITY,1.)
                    var sole:Vector3=pose[2]*leg[2]
                    check((pose[0]*leg[1]).distance_to(pose[1]*leg[1])<.0001,"split knee")
                    check((pose[1]*leg[2]).distance_to(sole)<.0001,"split boot")
                    if i>0: check(sole.distance_to(prev)<.027,"gait discontinuity")
                    prev=sole
        if kind=="armor":
            for d in [0.,actor.RUN,actor.RUN+PI*actor.RADIUS,2.*actor.RUN+PI*actor.RADIUS,actor.BELT]:
                var a:Transform3D=actor.shoe_pose(d-.0001,1.)
                var b:Transform3D=actor.shoe_pose(d+.0001,1.)
                check(a.origin.distance_to(b.origin)<.0003 and a.basis.x.distance_to(b.basis.x)<.001,"jump in belt")
        actor.free()
    var study=scene.instantiate()
    root.add_child(study)
    for kind in ["infantry","special_forces","mechanized","armor","air_defense","artillery"]:
        for fighting in [false,true]:
            study.activity(not fighting,true)
            study.inspect(kind,1,3,Color.WHITE,fighting)
            for j in range(40): study.tick_pose(1./30.)
            study.activity(false,false)
            check(study.travel==0. and study.clock==0.,"reduced motion")
    var detail=scene.instantiate()
    root.add_child(detail)
    detail.field_cache=study.field_cache
    detail.inspect("artillery",1,3,Color.WHITE,true)
    check(detail.soil!=study.soil,"contact uniforms shared between views")
    detail.activity(false,true,false)
    detail.tick_pose(.055)
    check(not detail.plume.visible,"disabled plume rendered")
    detail.activity(false,true,true)
    detail.tick_pose(.037)
    check(detail.plume.visible,"missing active plume")
    detail.free()
    study.free()
    print("Pose checks ", "failed" if failed else "passed", " for ",KINDS.size()," classes")
    quit(1 if failed else 0)
