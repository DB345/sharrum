extends SceneTree
func _initialize():
    for cue in ["Dawn", "Accord", "Frontier", "Click", "Alert", "Intel", "Convoy", "Army", "Province", "Join", "Nuclear", "Strike", "Battle"]:
        var clip = load("res://audio/" + cue + ".ogg")
        if not clip is AudioStreamOggVorbis or clip.get_length() < 0.1:
            push_error("Missing clip " + cue)
            quit(1)
            return
        print(cue, " ", clip.get_length())
    quit()
