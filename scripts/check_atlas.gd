# godot --headless --path client --script ../scripts/check_atlas.gd
extends SceneTree

func _initialize():
    run.call_deferred()

func run():
    var stage = load("res://scenes/Inspection.tscn").instantiate()
    root.add_child(stage)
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
    for name in ["land", "ocean"]:
        var shader := Shader.new()
        shader.code = FileAccess.get_file_as_string("res://terrain/" + name + ".gdshader")
        if shader.get_shader_uniform_list().is_empty():
            push_error("Invalid shader: " + name)
            quit(1)
            return
    print("Atlas scenes, cache, batching, replacement and shaders passed")
    quit()
