extends SceneTree
# Exercise actual 3D inspector scenes. These are fixed art test cases, never campaign data.
func _initialize():
    call_deferred("review")

func review():
    var output := OS.get_cmdline_user_args()[0]
    var scene := load("res://scenes/Inspection.tscn") as PackedScene
    var cases := [
        ["Village",1493,1,"Hills",false,"Tower",false,false,0,0,false],
        ["Harbor",2078,7,"Urban",true,"Pagoda",true,false,1,2,false],
        ["OldTown",2038,5,"Urban",true,"Columns",true,false,0,0,false],
        ["Metro",3676,7,"Urban",false,"Capitol",true,false,1,0,false],
        ["Desert",1425,5,"Urban",false,"Minarets",true,true,0,0,false],
        ["Night",2078,7,"Urban",true,"Pagoda",true,false,1,2,true],
        ["Works",1602,4,"Urban",false,"Spire",false,false,2,1,false]]
    for item in cases:
        var actor = scene.instantiate()
        root.add_child(actor)
        if actor.has_method("city_context"):
            actor.city_context(item[5],item[6],item[7],item[8],item[9],item[10],3)
        actor.inspect("city",item[1],item[2],Color("4770aa"),false,item[3],item[4])
        await capture(actor,output,item[0])
    for kind in ["infantry","special_forces","armor","mechanized","artillery","air_defense"]:
        var actor = scene.instantiate()
        root.add_child(actor)
        actor.inspect(kind,1,3,Color("4770aa"),false)
        await capture(actor,output,kind)
    quit()

func capture(actor,output,title):
    actor.size=Vector2(1000,506)
    actor.show_model(true)
    actor.set_process(false)
    actor.clock=0
    actor.frame()
    var stage: SubViewport=actor.get_node("Model/Stage")
    stage.render_target_update_mode=SubViewport.UPDATE_ALWAYS
    await process_frame
    await RenderingServer.frame_post_draw
    await RenderingServer.frame_post_draw
    var photo=stage.get_texture().get_image()
    print(title," ",photo.get_size()," batches ",actor.root.get_child_count())
    if photo.save_png(output+"/"+title+".png")!=OK:
        push_error("Failed to save "+title)
    actor.free()
