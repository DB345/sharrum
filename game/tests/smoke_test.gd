extends SceneTree
## Headless check that the extension loads and the simulation runs inside Godot.
## Run from the game folder:  godot --headless --script res://tests/smoke_test.gd

func _init() -> void:
	var sim := SharrumSim.new()
	var data_dir := "res://data"
	var err: String = sim.load_world(data_dir)
	if err != "":
		printerr("FAIL load_world: ", err)
		quit(1)
		return
	var img := Image.new()
	img.load_png_from_buffer(FileAccess.get_file_as_bytes("res://data/map/provinces.png"))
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

	# Player controls: the AI leaves the player's realm alone; the chronicle reports successions.
	var hatti := -1
	for r in sim.get_realm_count():
		if sim.get_realm_info(r)["key"] == "hatti":
			hatti = r
	sim.set_player_realm(hatti)
	sim.set_realm_policy(hatti, 0.3, 9.0, 0.05)
	sim.advance_days(360 * 20)
	var h: Dictionary = sim.get_realm_info(hatti)
	if sim.get_player_realm() != hatti or not h["player"] or absf(h["tax_rate"] - 0.3) > 1e-6 \
			or absf(h["ration"] - 9.0) > 1e-6 or absf(h["austerity"] - 0.5) > 1e-4:
		printerr("FAIL player realm: ", h)
		quit(1)
		return
	var events: Array = sim.take_events()
	if events.is_empty() or not sim.take_events().is_empty():
		printerr("FAIL take_events: expected entries once, then none")
		quit(1)
		return
	print("Player Hatti after 20 more years: tax %.2f, ration %.1f, austerity %.2f; %d chronicle lines, first: %s" % [
		h["tax_rate"], h["ration"], h["austerity"], events.size(), events[0]["text"]])
	# Events: a player realm's event waits for a choice.
	if not sim.fire_event("grain_ships", hatti):
		printerr("FAIL fire_event")
		quit(1)
		return
	var pending: Array = sim.get_pending_events()
	if pending.size() != 1 or pending[0]["choices"].size() < 2:
		printerr("FAIL get_pending_events: ", pending)
		quit(1)
		return
	print("Event: %s. %s Choices: %s" % [pending[0]["title"], pending[0]["text"], ", ".join(pending[0]["choices"])])
	if not sim.choose_event(pending[0]["serial"], 0) or not sim.get_pending_events().is_empty():
		printerr("FAIL choose_event")
		quit(1)
		return
	var last: Array = sim.take_events()
	print("Chronicle: ", last[-1]["text"])
	# Diplomacy: relations, a gift, a letter.
	var rels: Array = sim.get_relations(hatti)
	if rels.size() != sim.get_realm_count() - 1 or not rels[0].has("their_opinion"):
		printerr("FAIL get_relations: ", rels)
		quit(1)
		return
	var friend: int = rels[0]["realm"]
	var before: float = sim.get_relations(hatti)[0]["their_opinion"]
	sim.send_gift(hatti, friend, sim.get_realm_info(hatti)["copper"] * 0.2)
	var after: Dictionary = sim.get_relations(hatti)[0]
	var gift_line: Array = sim.take_events()
	if gift_line.is_empty() or gift_line[-1]["other"] != friend:
		printerr("FAIL send_gift: ", gift_line)
		quit(1)
		return
	print("Diplomacy: %s (%+d -> %+d)" % [gift_line[-1]["text"], before, after["their_opinion"]])
	if sim.fire_event("aid_request", hatti):   # a letter needs a writer
		printerr("FAIL a letter fired without a writer")
		quit(1)
		return
	sim.take_events()
	for p in sim.get_pending_events():
		sim.choose_event(p["serial"], 1)
	# Decrees: the king's points.
	var info: Dictionary = sim.get_realm_info(hatti)
	if not info.has("pools") or info["pools"]["chariots"]["skill"] > 5 or info["pools"]["chariots"]["gain"] < 1:
		printerr("FAIL pools: ", info.get("pools"))
		quit(1)
		return
	var decrees: Array = sim.get_decrees(hatti, friend)
	if decrees.size() < 6:
		printerr("FAIL get_decrees: ", decrees)
		quit(1)
		return
	var envoy_before: float = sim.get_realm_info(hatti)["pools"]["messengers"]["points"]
	var sent: bool = sim.enact_decree(hatti, "send_envoy", friend)
	print("Points: %s; envoy sent: %s (messengers %d -> %d)" % [str(info["pools"]), sent, envoy_before,
		sim.get_realm_info(hatti)["pools"]["messengers"]["points"]])
	sim.set_player_realm(-1)
	print("PASS")
	quit(0)
