extends SceneTree
# A repeatable renderer workload, distinct from the headless pose benchmark.
# Force frame completion with a viewport readback. Run against both sets of
# shaders and scenes on the same runner, with the same .NET binary.
func _initialize():
    call_deferred("probe")

func probe():
    var scene:=load("res://scenes/Inspection.tscn") as PackedScene
    var group:=[]
    for kind in ["infantry","armor","mechanized","artillery","air_defense"]:
        var actor=scene.instantiate()
        root.add_child(actor)
        var stage:SubViewport=actor.prepare_piece(kind,true,false)
        stage.render_target_update_mode=SubViewport.UPDATE_ALWAYS
        group.append(actor)
    var vertices:=0
    for actor in group:
        for node in actor.root.get_children():
            if node is MultiMeshInstance3D:
                var mm:MultiMesh=node.multimesh
                vertices+=mm.instance_count*mm.mesh.get_faces().size()
    if vertices<=0:
        push_error("No map geometry reached the benchmark")
        quit(1)
        return
    print("Instanced triangles in five classes ",vertices/3)
    await measure("five classes",group,group[0].get_node("Stage"))
    for actor in group: actor.free()
    for kind in ["armor","city"]:
        var card=scene.instantiate()
        root.add_child(card)
        card.size=Vector2(680,344)
        card.city_context("Pagoda",true,false,1,2,true,3)
        card.activity(kind=="armor",true)
        card.inspect(kind,2078,7,Color("4770aa"),false,"Urban",true)
        card.show_model(true)
        card.set_process(false)
        await measure(kind,[card],card.get_node("Model/Stage"))
        card.free()
    quit()

func measure(label:String,actors:Array,stage:SubViewport):
    var times:=[]
    await process_frame
    for i in range(48):
        var start:=Time.get_ticks_usec()
        for actor in actors:
            if actor.map_piece: actor.motion(i/30.,false)
            else: actor.tick_pose(1./30.)
        await RenderingServer.frame_post_draw
        var frame:=stage.get_texture().get_image()
        if frame==null or frame.is_empty():
            push_error("missing frame")
            return
        if i>=8: times.append((Time.get_ticks_usec()-start)/1000.)
    times.sort()
    print("FRAME ",label," ",stage.size," median ",snappedf((times[19]+times[20])*.5,.1),
        " ms p95 ",snappedf(times[37],.1)," ms")
