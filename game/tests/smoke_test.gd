extends SceneTree
## Headless check that the extension loads and the simulation runs inside Godot.
## Run from the game folder:  godot --headless --script res://tests/smoke_test.gd

func _init() -> void:
	var sim := SharrumSim.new()
	var data_dir := ProjectSettings.globalize_path("res://data")
	var err: String = sim.load_world(data_dir)
	if err != "":
		printerr("FAIL load_world: ", err)
		quit(1)
		return
	var img := Image.load_from_file(ProjectSettings.globalize_path("res://data/map/provinces.png"))
	err = sim.load_map(img, data_dir.path_join("map/definition.csv"))
	if err != "":
		printerr("FAIL load_map: ", err)
		quit(1)
		return
	print("Loaded %d provinces, %d realms. Start: %s" % [sim.get_province_count(), sim.get_realm_count(), sim.get_date_text()])
	sim.start_drought(34.5, 39.2, 4.0, 0.8, 36)
	sim.advance_days(720)
	print("After two years: %s" % sim.get_date_text())
	for r in sim.get_realm_count():
		var info: Dictionary = sim.get_realm_info(r)
		print("  %-16s Strain %5.1f  tax %.2f  ration %4.1f  %s (%d; %s)" % [info["name"], info["strain"],
			info["tax_rate"], info["ration"], info["ruler"], info["ruler_age"], ", ".join(info["ruler_traits"])])
	print("PASS")
	quit(0)
