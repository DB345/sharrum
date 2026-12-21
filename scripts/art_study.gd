extends SceneTree
# Exercise actual 3D inspector scenes. These are fixed art test cases, never campaign data.
var film:=false
const SHOTS:=["Harbor","infantry","armor","special_forces","mechanized","artillery","air_defense","Night"]
const FRAMES:=72

func _initialize():
    call_deferred("review")

func review():
    film=OS.get_cmdline_user_args().has("film")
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
        if film and not SHOTS.has(item[0]): continue
        var actor = scene.instantiate()
        root.add_child(actor)
        if actor.has_method("city_context"):
            actor.city_context(item[5],item[6],item[7],item[8],item[9],item[10],3)
        if film: actor.weather=1 if item[0]=="Night" else 0
        actor.inspect("city",item[1],item[2],Color("4770aa"),false,item[3],item[4])
        await capture(actor,output,item[0])
    for kind in ["infantry","special_forces","armor","mechanized","artillery","air_defense"]:
        if film and not SHOTS.has(kind): continue
        var actor = scene.instantiate()
        root.add_child(actor)
        if film: actor.weather={"armor":2,"special_forces":2,"mechanized":1,"air_defense":1}.get(kind,0)
        actor.activity(film and kind in ["infantry","armor","mechanized","air_defense"],true)
        actor.inspect(kind,1,3,Color("4770aa"),film and kind=="artillery")
        await capture(actor,output,kind)
    if not film:
        for choice in [["city",1,"RainHarbor"],["city",2,"SnowHarbor"],["city",1,"RainNight"],
                ["armor",2,"SnowArmor"],["armor",1,"RainArmor"],["infantry",2,"SnowInfantry"],
                ["mechanized",1,"RainMechanized"],["special_forces",2,"SnowPatrol"]]:
            var scene_view=scene.instantiate()
            root.add_child(scene_view)
            scene_view.weather=choice[1]
            if choice[0]=="city":
                scene_view.city_context("Pagoda",true,false,1,2,choice[2]=="RainNight",3)
                scene_view.inspect("city",2078,7,Color("4770aa"),false,"Urban",true)
            else: scene_view.inspect(choice[0],1,3,Color("4770aa"),false)
            await capture(scene_view,output,choice[2])
        for kind in ["armor","infantry","artillery"]:
            var actor=scene.instantiate()
            root.add_child(actor)
            actor.inspect(kind,1,3,Color("4770aa"),true)
            actor.tick_pose(.047)
            await capture(actor,output,kind+"Discharge")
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
    if film:
        var offset:=SHOTS.find(title)*FRAMES
        for i in range(FRAMES):
            var t:float=float(i)/(FRAMES-1.)
            actor.yaw_offset=(smoothstep(0.,1.,t)-.5)*(.423 if actor.last[0]=="city" else .94)
            actor.tick_pose(1./30.)
            await RenderingServer.frame_post_draw
            var frame:=stage.get_texture().get_image()
            if frame.save_jpg(output+"/%04d.jpg"%(offset+i),.94)!=OK: push_error("film write")
    else:
        if photo.save_png(output+"/"+title+".png")!=OK: push_error("Failed to save "+title)
        if title in ["infantry","armor","mechanized","air_defense"]:
            # Hold camera and ground still so only the pose can change.
            actor.soil=null
            actor.motion(.31,false)
            await RenderingServer.frame_post_draw
            var pose_a:=stage.get_texture().get_image()
            actor.motion(.69,false)
            await RenderingServer.frame_post_draw
            var pose_b:=stage.get_texture().get_image()
            var changed:=0
            for y in range(0,pose_a.get_height(),3):
                for x in range(0,pose_a.get_width(),3):
                    var diff:=pose_a.get_pixel(x,y)-pose_b.get_pixel(x,y)
                    if absf(diff.r)+absf(diff.g)+absf(diff.b)>.082: changed+=1
            print(title," camera locked, changed samples ",changed)
            if changed<35: push_error("Pose did not move on screen: "+title)
            pose_a.save_png(output+"/"+title+"Stride.png")
            actor.motion(0.,false,0.,0.)
        if title in ["Harbor","armor"] and actor.has_method("expand_view"):
            await check_view(actor,output,title)
    actor.free()

func check_view(actor,output,title):
    var button:Button=actor.expand_button
    var pt:=button.get_global_rect().get_center()
    for down in [true,false]:
        var press:=InputEventMouseButton.new()
        press.button_index=MOUSE_BUTTON_LEFT
        press.position=pt
        press.pressed=down
        root.push_input(press,true)
        await process_frame
    var dialog:AcceptDialog
    for child in actor.get_children():
        if child is AcceptDialog: dialog=child
    if not dialog or not dialog.visible:
        push_error("Expand button did not open "+title)
        return
    await process_frame
    var view=dialog.get_child(0)
    for child in dialog.get_children():
        if child.has_method("orbit"): view=child
    var where:=Vector2(dialog.size)*.5
    # A held-button motion needs a real press to acquire GUI focus.
    var start:=InputEventMouseButton.new()
    start.button_index=MOUSE_BUTTON_LEFT
    start.button_mask=MOUSE_BUTTON_MASK_LEFT
    start.position=where
    start.pressed=true
    dialog.push_input(start,true)
    await process_frame
    var drag:=InputEventMouseMotion.new()
    drag.button_mask=MOUSE_BUTTON_MASK_LEFT
    drag.relative=Vector2(57,28)
    drag.position=where+drag.relative
    dialog.push_input(drag,true)
    await process_frame
    var release:=InputEventMouseButton.new()
    release.button_index=MOUSE_BUTTON_LEFT
    release.position=drag.position
    release.pressed=false
    dialog.push_input(release,true)
    await process_frame
    var zoom:=InputEventMouseButton.new()
    zoom.button_index=MOUSE_BUTTON_WHEEL_UP
    zoom.pressed=true
    zoom.position=where
    dialog.push_input(zoom,true)
    await process_frame
    await RenderingServer.frame_post_draw
    if view.yaw_offset==0. or view.tilt_offset==0. or view.preview_zoom<=1. or view.camera.size>=view.base_size:
        push_error("Drag or zoom did not reach "+title)
    print("Expanded ",title," rotation ",view.yaw_offset," zoom ",view.preview_zoom)
    dialog.get_texture().get_image().save_png(output+"/Expanded"+title+".png")
    var reset:=InputEventMouseButton.new()
    reset.button_index=MOUSE_BUTTON_LEFT
    reset.double_click=true
    reset.pressed=true
    reset.position=where
    dialog.push_input(reset,true)
    await process_frame
    if view.preview_zoom!=1. or view.yaw_offset!=0. or view.tilt_offset!=0.:
        push_error("Inspector reset failed for "+title)
    dialog.hide()
    await process_frame
