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
        # The headless dummy renderer returns zeroes for MultiMesh reads.
        # The CI proof uses the compatibility renderer for binding checks.
        var rendered:=DisplayServer.get_name()!="headless"
        var seen:={}
        for node in actor.root.get_children():
            if node is MultiMeshInstance3D:
                var mm:MultiMesh=node.multimesh
                check(mm.mesh.material==actor.rig_material,"unbound pose material")
                for i in range(mm.instance_count):
                    var bone:=roundi(mm.get_instance_custom_data(i).b)
                    seen[bone]=true
                    check(bone>=0 and bone<=13,"bone outside palette")
        for i in range(121):
            actor.motion(i/60.,false)
            for r in actor.pose_rows:
                check(r.is_finite() and absf(r.w)<6.,kind+" invalid pose")
        var running:Vector4=actor.rig_material.get_shader_parameter("running")
        if kind in ["infantry","special_forces"]:
            check(not rendered or seen.has(13),"missing shoulder rig")
            check(actor.pose_rows[30]!=actor.pose_rows[0],"rigid arms")
            for i in range(1,9): check(not rendered or seen.has(i),"missing limb "+str(i))
        else:
            check((not rendered or seen.has(11)) and running.y!=0.,kind+" wheel stopped")
            if kind in ["armor","artillery"]: check((not rendered or seen.has(12)) and running.x>0.,"belt stopped")
        actor.motion(0.,false,0.,0.)
        var rows:PackedVector4Array=actor.rig_material.get_shader_parameter("pose")
        for i in range(11):
            var a:=rows[i*3]
            var b:=rows[i*3+1]
            var c:=rows[i*3+2]
            check(a.is_equal_approx(Vector4(1,0,0,0)) and b.is_equal_approx(Vector4(0,1,0,0))
                and c.is_equal_approx(Vector4(0,0,1,0)),kind+" failed to return to rest")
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
