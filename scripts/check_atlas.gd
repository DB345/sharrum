# godot --headless --path client --script ../scripts/check_atlas.gd
extends SceneTree

func _initialize():
    run.call_deferred()

func run():
    var stage = load("res://scenes/Inspection.tscn").instantiate()
    root.add_child(stage)
    var dawn = load("res://art/dawn.webp")
    var title = load("res://art/dawn.gdshader")
    if not dawn or dawn.get_width() < 1280 or not title:
        push_error("Title artwork or material missing")
        quit(1)
        return
    title.get_shader_uniform_list()
    var tiles := {}
    for spec in [["city", 0, false, "Plains", false], ["city", 5, false, "Plains", true],
        ["city", 4, false, "Mountains", false], ["city", 5, false, "Desert", false],
        ["armor", 3, false, "", false], ["infantry", 3, false, "", false],
        ["artillery", 3, false, "", false], ["mechanized", 3, true, "", false]]:
        stage.inspect(spec[0], 1, spec[1], Color.BLUE, spec[2], spec[3], spec[4])
        var tile = stage.get_node("Painting").texture
        tiles[[tile.atlas.resource_path, tile.region.position]] = true
    if tiles.size() != 8:
        push_error("Illustrations missing")
        quit(1)
        return
    for enabled in [true, false, true]:
        stage.get_node("Switch").button_pressed = enabled
        await process_frame
        if stage.get_node("Model").visible != enabled or stage.get_node("Painting").visible == enabled:
            push_error("Inspection toggle failed")
            quit(1)
            return
    for kind in ["city", "armor", "infantry", "artillery", "mechanized"]:
        for level in [0, 3, 8] if kind == "city" else [0, 3]:
            stage.inspect(kind, 1, level, Color.BLUE, true)
            await process_frame
            var model = stage.root
            stage.inspect(kind, 1, level, Color.BLUE, true)
            if model != stage.root or model.get_child_count() < 4:
                push_error("Invalid stage or broken cache: " + kind)
                quit(1)
                return
            if kind == "city" and model.get_child_count() > 12:
                push_error("City meshes were not batched")
                quit(1)
                return
            stage.inspect(kind, 2, level, Color.RED, false)
            await process_frame
            if is_instance_valid(model):
                push_error("Old model remains after changing selection")
                quit(1)
                return
    for kind in ["armor","mechanized","artillery","air_defense","infantry","special_forces",
        "air/fighter","air/cas","air/bomber","air/transport","air/drone",
        "sea/patrol","sea/carrier","sea/destroyer","sea/transport","sea/submarine"]:
        var piece = load("res://scenes/Inspection.tscn").instantiate()
        root.add_child(piece)
        var view = piece.prepare_piece(kind)
        if not view.transparent_bg or piece.root.get_child_count() < 3 or not view.get_texture():
            push_error("Map model missing: " + kind)
            quit(1)
            return
        piece.queue_free()
        await process_frame
    for name in ["land", "ocean"]:
        var shader := Shader.new()
        shader.code = FileAccess.get_file_as_string("res://terrain/" + name + ".gdshader")
        if shader.get_shader_uniform_list().is_empty():
            push_error("Invalid shader: " + name)
            quit(1)
            return
    print("Title, eight illustrations, toggle, scenes, cache, batching, replacement and shaders passed")
    quit()
