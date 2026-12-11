extends Node2D
## Sharrum prototype: shows the province map, runs the simulation clock and lets you inspect provinces.
## Controls: click or tap a province; drag to pan; mouse wheel or pinch to zoom;
## space to pause, 1-3 for speed. "Play as" hands one realm's tax, rations and relief to you,
## and its events: the clock stops until you choose.
## On narrow screens (phones) the panels become tabs along the bottom.

const DAYS_PER_STEP := [0, 1, 5, 20]   # pause, normal, fast, fastest (days per 0.1 s)
const STEP_SECONDS := 0.1
const MAP_MODES := ["Realms", "Strain", "Grain stores", "Unrest", "Drought", "Culture"]
const REALM_COLORS := {
	"ahhiyawa": Color("5b7fa6"), "wilusa": Color("c9a43a"), "seha": Color("96aa5a"),
	"arzawa": Color("d0813f"), "hatti": Color("a8443a"), "isuwa": Color("786ea0"),
	"mitanni": Color("7d5aa6"), "alashiya": Color("3f8f8a"),
}
const NO_REALM_COLOR := Color(0.55, 0.52, 0.45, 0.18)   # independent lands: barely tinted
const TINT_ALPHA := 0.55
const CHRONICLE_LINES := 10
const COMPACT_WIDTH := 820.0     # below this many logical pixels wide, use the phone layout
const DRAG_THRESHOLD := 10.0     # pixels a press may move and still count as a click
const MAX_ZOOM := 8.0

var sim: SharrumSim
var background: Sprite2D
var map_sprite: Sprite2D
var map_material: ShaderMaterial
var palette_img: Image
var palette_tex: ImageTexture
var camera: Camera2D

var date_label: Label
var info_label: Label
var mode_button: OptionButton
var play_button: OptionButton
var ctl_panel: PanelContainer
var ctl_box: VBoxContainer
var ctl_sliders: VBoxContainer
var bar: HFlowContainer
var info_panel: PanelContainer
var chron_panel: PanelContainer
var tabs: TabContainer
var tab_scrolls: Array[ScrollContainer] = []
var compact := false
var ctl_title: Label
var ctl_stats: Label
var tax_slider: HSlider
var ration_slider: HSlider
var relief_slider: HSlider
var tax_value: Label
var ration_value: Label
var relief_value: Label
var chronicle_label: Label
var chronicle: PackedStringArray = []
var syncing := false
var points_label: Label
var decree_buttons := {}        # decree key -> Button
var gift_button: Button
var grain_button: Button
var dip_realm: OptionButton     # the other king, for the player's diplomacy
var dip_label: Label
var pact_button: Button
var event_panel: PanelContainer
var event_title: Label
var event_text: Label
var event_buttons: VBoxContainer
var event_serial := -1       # the event on screen, or -1
var resume_speed := 1        # speed to return to after answering an event

var speed := 0
var acc := 0.0
var selected := -1
var panning := false
var left_down := false
var drag_moved := false
var press_pos := Vector2.ZERO
var touches := {}            # touch index -> position
var pinch_dist := 0.0
var pinch_zoom := 1.0


func _ready() -> void:
	# Phones and browsers report high-density screens; scale the interface to match.
	if OS.has_feature("web") or OS.has_feature("mobile"):
		get_window().content_scale_factor = maxf(1.0, DisplayServer.screen_get_scale())
	sim = SharrumSim.new()
	var data_dir := "res://data"
	var err: String = sim.load_world(data_dir)
	if err != "":
		_fatal("Could not load the world: " + err)
		return
	# provinces.png is kept as a raw file (not imported), so its colours stay exact and it ships with exports.
	var map_img := Image.new()
	if map_img.load_png_from_buffer(FileAccess.get_file_as_bytes("res://data/map/provinces.png")) != OK:
		_fatal("Could not read data/map/provinces.png")
		return
	err = sim.load_map(map_img, data_dir.path_join("map/definition.csv"))
	if err != "":
		_fatal("Could not load the map: " + err)
		return
	_build_map()
	_build_ui()
	get_viewport().size_changed.connect(_layout)
	_layout()
	_debug_args()
	_fit_camera()
	_refresh()


func _build_map() -> void:
	var index_img: Image = sim.get_index_image()
	var painting: Texture2D = load("res://data/map/background.jpg")
	if painting != null:
		background = Sprite2D.new()
		background.centered = false
		background.texture = painting
		add_child(background)
	map_sprite = Sprite2D.new()
	map_sprite.centered = false
	map_sprite.texture = ImageTexture.create_from_image(index_img)
	map_sprite.texture_filter = CanvasItem.TEXTURE_FILTER_NEAREST
	map_material = ShaderMaterial.new()
	map_material.shader = load("res://shaders/province_map.gdshader")
	palette_img = Image.create(sim.get_province_count() + 2, 1, false, Image.FORMAT_RGBA8)
	palette_tex = ImageTexture.create_from_image(palette_img)
	map_material.set_shader_parameter("palette", palette_tex)
	map_sprite.material = map_material
	add_child(map_sprite)

	camera = Camera2D.new()
	add_child(camera)
	camera.make_current()


# Debugging from the command line:  godot --path game -- --play=hatti --event=grain_ships --mode=Culture
func _debug_args() -> void:
	for arg in OS.get_cmdline_user_args():
		if arg.begins_with("--play="):
			for i in play_button.item_count:
				var realm := play_button.get_item_id(i) - 1
				if realm >= 0 and sim.get_realm_info(realm)["key"] == arg.trim_prefix("--play="):
					play_button.select(i)
					_on_play_as(i)
		elif arg.begins_with("--mode="):
			mode_button.select(MAP_MODES.find(arg.trim_prefix("--mode=")))
		elif arg.begins_with("--event="):
			sim.fire_event(arg.trim_prefix("--event="), maxi(0, sim.get_player_realm()))
			_refresh()


func _panel_style() -> StyleBoxFlat:
	var sb := StyleBoxFlat.new()
	sb.bg_color = Color(0.13, 0.10, 0.07, 0.86)
	sb.set_corner_radius_all(6)
	sb.set_content_margin_all(10)
	return sb


func _build_ui() -> void:
	var layer := CanvasLayer.new()
	add_child(layer)
	var style := _panel_style()

	bar = HFlowContainer.new()
	bar.add_theme_constant_override("h_separation", 10)
	bar.add_theme_constant_override("v_separation", 6)
	layer.add_child(bar)

	date_label = Label.new()
	date_label.custom_minimum_size = Vector2(270, 0)   # fits "1350 BCE, month 12  (paused)", so buttons stay put
	date_label.add_theme_font_size_override("font_size", 20)
	date_label.add_theme_constant_override("outline_size", 6)
	date_label.add_theme_color_override("font_outline_color", Color(0.1, 0.07, 0.04))
	bar.add_child(date_label)

	for i in DAYS_PER_STEP.size():
		var b := Button.new()
		b.text = ["Pause", "Play", "Fast", "Fastest"][i]
		b.pressed.connect(_set_speed.bind(i))
		bar.add_child(b)

	mode_button = OptionButton.new()
	for m in MAP_MODES:
		mode_button.add_item(m)
	mode_button.item_selected.connect(func(_i: int) -> void: _refresh())
	bar.add_child(mode_button)

	var drought := Button.new()
	drought.text = "Drought (debug)"
	drought.pressed.connect(func() -> void:
		sim.start_drought(34.5, 39.2, 4.0, 0.8, 36)
		_refresh())
	bar.add_child(drought)

	play_button = OptionButton.new()
	play_button.add_item("Watch only", 0)
	for r in sim.get_realm_count():
		play_button.add_item("Play as " + sim.get_realm_info(r)["name"], r + 1)
	play_button.item_selected.connect(_on_play_as)
	bar.add_child(play_button)

	_build_controls(layer)
	_build_chronicle(layer)
	_build_event_panel(layer)
	ctl_panel.add_theme_stylebox_override("panel", style)
	chron_panel.add_theme_stylebox_override("panel", style)

	info_panel = PanelContainer.new()
	info_panel.add_theme_stylebox_override("panel", style)
	layer.add_child(info_panel)
	info_label = Label.new()
	info_label.text = "Tap a province."
	info_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	info_label.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	info_panel.add_child(info_label)

	# Phone layout: the same three panels' contents, as tabs along the bottom.
	tabs = TabContainer.new()
	tabs.add_theme_stylebox_override("panel", style)
	tabs.visible = false
	layer.add_child(tabs)
	for title in ["Province", "Your realm", "Chronicle"]:
		var sc := ScrollContainer.new()
		sc.name = title
		sc.horizontal_scroll_mode = ScrollContainer.SCROLL_MODE_DISABLED
		tabs.add_child(sc)
		tab_scrolls.append(sc)


func _build_controls(layer: CanvasLayer) -> void:
	ctl_panel = PanelContainer.new()
	ctl_panel.visible = false
	layer.add_child(ctl_panel)
	ctl_box = VBoxContainer.new()
	ctl_box.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	ctl_panel.add_child(ctl_box)
	var box := ctl_box
	ctl_title = Label.new()
	ctl_title.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	ctl_title.text = "You are watching. Choose a realm under \"Watch only\" to rule it."
	box.add_child(ctl_title)
	ctl_sliders = VBoxContainer.new()
	ctl_sliders.visible = false
	box.add_child(ctl_sliders)
	var rows := [
		["Grain tax", 0.0, 50.0, 1.0],
		["Palace rations", 0.0, 100.0, 5.0],
		["Famine relief", 0.0, 40.0, 1.0],
	]
	var sliders: Array[HSlider] = []
	var values: Array[Label] = []
	for row in rows:
		var line := HBoxContainer.new()
		var caption := Label.new()
		caption.text = row[0]
		caption.custom_minimum_size = Vector2(110, 0)
		line.add_child(caption)
		var slider := HSlider.new()
		slider.min_value = row[1]
		slider.max_value = row[2]
		slider.step = row[3]
		slider.size_flags_horizontal = Control.SIZE_EXPAND_FILL
		slider.value_changed.connect(func(_v: float) -> void: _on_policy_changed())
		line.add_child(slider)
		var value := Label.new()
		value.custom_minimum_size = Vector2(100, 0)
		line.add_child(value)
		ctl_sliders.add_child(line)
		sliders.append(slider)
		values.append(value)
	tax_slider = sliders[0]
	ration_slider = sliders[1]
	relief_slider = sliders[2]
	tax_value = values[0]
	ration_value = values[1]
	relief_value = values[2]
	ctl_stats = Label.new()
	ctl_stats.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	ctl_sliders.add_child(ctl_stats)
	_build_decrees()
	_build_diplomacy()


# The king's points and the decrees he can spend them on.
func _build_decrees() -> void:
	ctl_sliders.add_child(HSeparator.new())
	points_label = Label.new()
	points_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	points_label.tooltip_text = "Tablets: the palace scribes. Messengers: letters and envoys between courts. " + \
		"Chariots: the king's soldiers. Each fills every month by the king's skill in it."
	points_label.mouse_filter = Control.MOUSE_FILTER_PASS
	ctl_sliders.add_child(points_label)
	var flow := HFlowContainer.new()
	for d in sim.get_decrees(0):
		if d["needs_other"]:
			continue   # envoys go with the diplomacy buttons
		var b := Button.new()
		b.tooltip_text = d["desc"]
		b.pressed.connect(_on_decree.bind(d["key"]))
		flow.add_child(b)
		decree_buttons[d["key"]] = b
	ctl_sliders.add_child(flow)


func _on_decree(key: String) -> void:
	var me: int = sim.get_player_realm()
	if me >= 0 and sim.enact_decree(me, key, _dip_target()):
		_drain_events()
		_update_controls()
		_refresh()


# The brotherhood of kings: gifts, grain and treaties with one other realm at a time.
func _build_diplomacy() -> void:
	ctl_sliders.add_child(HSeparator.new())
	var line := HBoxContainer.new()
	var caption := Label.new()
	caption.text = "Write to"
	caption.custom_minimum_size = Vector2(110, 0)
	line.add_child(caption)
	dip_realm = OptionButton.new()
	dip_realm.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	for r in sim.get_realm_count():
		dip_realm.add_item(sim.get_realm_info(r)["name"], r)
	dip_realm.select(-1)   # until the player picks, show the best friend
	dip_realm.item_selected.connect(func(_i: int) -> void: _update_controls())
	line.add_child(dip_realm)
	ctl_sliders.add_child(line)
	dip_label = Label.new()
	dip_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	ctl_sliders.add_child(dip_label)
	var buttons := HFlowContainer.new()
	gift_button = Button.new()
	gift_button.tooltip_text = "A tenth of your copper as a greeting gift. A proud king counts it."
	gift_button.pressed.connect(_on_diplomacy.bind("gift"))
	buttons.add_child(gift_button)
	grain_button = Button.new()
	grain_button.tooltip_text = "A tenth of your granary. Grain in a famine is long remembered."
	grain_button.pressed.connect(_on_diplomacy.bind("grain"))
	buttons.add_child(grain_button)
	for d in sim.get_decrees(0):
		if not d["needs_other"]:
			continue
		var b := Button.new()
		b.tooltip_text = d["desc"]
		b.pressed.connect(_on_decree.bind(d["key"]))
		buttons.add_child(b)
		decree_buttons[d["key"]] = b
	pact_button = Button.new()
	pact_button.pressed.connect(_on_diplomacy.bind("pact"))
	buttons.add_child(pact_button)
	ctl_sliders.add_child(buttons)


func _dip_target() -> int:
	return dip_realm.get_item_id(dip_realm.selected) if dip_realm.selected >= 0 else -1


func _on_diplomacy(what: String) -> void:
	var me: int = sim.get_player_realm()
	var other := _dip_target()
	if me < 0 or other < 0 or other == me:
		return
	var r: Dictionary = sim.get_realm_info(me)
	var messengers: float = r["pools"]["messengers"]["points"]
	match what:
		"gift":
			if not sim.send_gift(me, other, r["copper"] * 0.1):
				_add_chronicle("You need %d messengers to send a gift." % r["gift_cost"])
		"grain":
			if not sim.send_grain(me, other, r["granary"] * 0.1):
				_add_chronicle("You need %d messengers to send grain." % r["grain_cost"])
		"pact":
			if _relation(me, other).get("pact", false):
				sim.break_pact(me, other)
			elif messengers < r["pact_cost"]:
				_add_chronicle("You need %d messengers to offer brotherhood." % r["pact_cost"])
			else:
				sim.propose_pact(me, other)
	_drain_events()
	_update_controls()


func _relation(me: int, other: int) -> Dictionary:
	for rel in sim.get_relations(me):
		if rel["realm"] == other:
			return rel
	return {}


func _build_chronicle(layer: CanvasLayer) -> void:
	chron_panel = PanelContainer.new()
	layer.add_child(chron_panel)
	chronicle_label = Label.new()
	chronicle_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	chronicle_label.size_flags_horizontal = Control.SIZE_EXPAND_FILL
	chronicle_label.text = "Chronicle"
	chron_panel.add_child(chronicle_label)


# Events for the player's realm stop the clock and wait for a choice.
func _build_event_panel(layer: CanvasLayer) -> void:
	event_panel = PanelContainer.new()
	var sb := _panel_style()
	sb.bg_color = Color(0.20, 0.15, 0.09, 0.97)
	sb.border_color = Color(0.78, 0.62, 0.33)
	sb.set_border_width_all(2)
	sb.set_content_margin_all(16)
	event_panel.add_theme_stylebox_override("panel", sb)
	event_panel.visible = false
	layer.add_child(event_panel)
	var box := VBoxContainer.new()
	box.add_theme_constant_override("separation", 10)
	event_panel.add_child(box)
	event_title = Label.new()
	event_title.add_theme_font_size_override("font_size", 22)
	event_title.add_theme_color_override("font_color", Color(0.95, 0.85, 0.6))
	box.add_child(event_title)
	event_text = Label.new()
	event_text.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	box.add_child(event_text)
	event_buttons = VBoxContainer.new()
	event_buttons.add_theme_constant_override("separation", 6)
	box.add_child(event_buttons)


func _player_event() -> Dictionary:
	var realm: int = sim.get_player_realm()
	for e in sim.get_pending_events():
		if e["realm"] == realm:
			return e
	return {}


func _show_event() -> void:
	if event_serial >= 0:
		return
	var e := _player_event()
	if e.is_empty():
		return
	if speed > 0:
		resume_speed = speed
	_set_speed(0)
	event_serial = e["serial"]
	event_title.text = e["title"]
	event_text.text = e["text"]
	for c in event_buttons.get_children():
		c.queue_free()
	var labels: Array = e["choices"]
	var hints: Array = e["hints"]
	for i in labels.size():
		var b := Button.new()
		b.text = labels[i] + ("\n" + hints[i] if hints[i] != "" else "")
		b.custom_minimum_size = Vector2(0, 48)
		b.pressed.connect(_on_event_choice.bind(i))
		event_buttons.add_child(b)
	_place_event_panel()
	event_panel.visible = true


func _place_event_panel() -> void:
	var vp := get_viewport().get_visible_rect().size
	var w := minf(480.0, vp.x - 24.0)
	event_text.custom_minimum_size = Vector2(w - 36.0, 0)
	event_panel.reset_size()
	event_panel.size.x = w
	await get_tree().process_frame
	event_panel.position = ((vp - event_panel.size) / 2.0).round()


func _on_event_choice(choice: int) -> void:
	sim.choose_event(event_serial, choice)
	event_serial = -1
	event_panel.visible = false
	_refresh()
	if _player_event().is_empty():
		_set_speed(resume_speed)
		_refresh()


# Places the panels for the screen: side panels on wide screens, bottom tabs on narrow ones.
func _layout() -> void:
	var vp := get_viewport().get_visible_rect().size
	compact = vp.x < COMPACT_WIDTH
	bar.position = Vector2(8, 8)
	bar.size = Vector2(vp.x - 16, 0)
	bar.reset_size()
	bar.size.x = vp.x - 16
	await get_tree().process_frame     # let the bar wrap before measuring it
	var top := bar.position.y + bar.size.y + 8
	var contents: Array[Control] = [info_label, ctl_box, chronicle_label]
	var panels: Array[PanelContainer] = [info_panel, ctl_panel, chron_panel]
	for i in 3:
		var holder: Control = tab_scrolls[i] if compact else panels[i]
		if contents[i].get_parent() != holder:
			contents[i].get_parent().remove_child(contents[i])
			holder.add_child(contents[i])
	tabs.visible = compact
	info_panel.visible = not compact
	chron_panel.visible = not compact
	ctl_panel.visible = not compact and sim.get_player_realm() >= 0
	if compact:
		var h := clampf(vp.y * 0.4, 160.0, vp.y - top - 40.0)
		tabs.position = Vector2(0, vp.y - h)
		tabs.size = Vector2(vp.x, h)
		for c in contents:
			c.custom_minimum_size = Vector2(vp.x - 36, 0)
	else:
		info_panel.position = Vector2(12, top)
		info_panel.size = Vector2(340, 0)
		info_label.custom_minimum_size = Vector2(340, 0)
		ctl_box.custom_minimum_size = Vector2(360, 0)
		ctl_panel.reset_size()
		ctl_panel.position = Vector2(vp.x - 12 - 360, top)
		chronicle_label.custom_minimum_size = Vector2(480, 0)
		chron_panel.reset_size()
		chron_panel.position = Vector2(12, vp.y - 12 - chron_panel.size.y)
		if not chronicle_label.resized.is_connected(_place_chronicle):
			chronicle_label.resized.connect(_place_chronicle)
	if event_panel.visible:
		_place_event_panel()
	_clamp_camera()


func _place_chronicle() -> void:
	if compact:
		return
	chron_panel.reset_size()
	chron_panel.position.y = get_viewport().get_visible_rect().size.y - 12 - chron_panel.size.y


func _on_play_as(index: int) -> void:
	var realm := play_button.get_item_id(index) - 1
	sim.set_player_realm(realm)
	if event_serial >= 0:      # the old realm's open event is left to its new AI ruler
		event_serial = -1
		event_panel.visible = false
	if realm >= 0:
		var r: Dictionary = sim.get_realm_info(realm)
		_add_chronicle("You now rule %s in the name of %s." % [r["name"], r["ruler"]])
	ctl_panel.visible = realm >= 0 and not compact
	ctl_sliders.visible = realm >= 0
	dip_realm.select(-1)
	if realm < 0:
		ctl_title.text = "You are watching. Choose a realm under \"Watch only\" to rule it."
	if compact and realm >= 0:
		tabs.current_tab = 1
	_sync_sliders()
	_refresh()


func _sync_sliders() -> void:
	var realm: int = sim.get_player_realm()
	if realm < 0:
		return
	var r: Dictionary = sim.get_realm_info(realm)
	syncing = true
	tax_slider.value = roundf(r["tax_rate"] * 100.0)
	ration_slider.value = roundf(r["ration"] / r["full_ration"] * 20.0) * 5.0
	relief_slider.value = roundf(r["relief"] * 100.0)
	syncing = false
	_on_policy_changed()


func _on_policy_changed() -> void:
	tax_value.text = "%d%%" % tax_slider.value
	ration_value.text = "%d%%" % ration_slider.value
	relief_value.text = "%d%% a month" % relief_slider.value
	var realm: int = sim.get_player_realm()
	if syncing or realm < 0:
		return
	var full: float = sim.get_realm_info(realm)["full_ration"]
	sim.set_realm_policy(realm, tax_slider.value / 100.0, full * ration_slider.value / 100.0,
		relief_slider.value / 100.0)
	_update_controls()


func _update_controls() -> void:
	var realm: int = sim.get_player_realm()
	if realm < 0:
		return
	var r: Dictionary = sim.get_realm_info(realm)
	ctl_title.text = "You rule %s\n%s, aged %d (%s)" % [r["name"], r["ruler"], r["ruler_age"],
		", ".join(r["ruler_traits"])]
	ctl_stats.text = "Strain %d / 100 · Granary %d t\nFood short %d%% · Unrest %d%% · Austerity %d%%" % [
		roundi(r["strain"]), r["granary"], roundi(r["food_shortfall"] * 100.0),
		roundi(r["avg_unrest"] * 100.0), roundi(r["austerity"] * 100.0)]
	var pools: Dictionary = r["pools"]
	var parts := []
	for pool in ["tablets", "messengers", "chariots"]:
		var p: Dictionary = pools[pool]
		parts.append("%s %d (+%d)" % [pool.capitalize(), p["points"], p["gain"]])
	points_label.text = " · ".join(parts) + ("\nChariots guard the coast: %d months" % r["guard"] if r["guard"] > 0 else "")
	var other := _dip_target()
	if other < 0 or other == realm:   # nobody writes to himself: pick the best friend
		var rels: Array = sim.get_relations(realm)
		if not rels.is_empty():
			dip_realm.select(dip_realm.get_item_index(rels[0]["realm"]))
			other = rels[0]["realm"]
	for d in sim.get_decrees(realm, other):
		var b: Button = decree_buttons.get(d["key"])
		if b:
			b.text = "%s (%d %s)" % [d["name"], d["cost"], d["pool"]]
			b.disabled = not d["available"]
	gift_button.text = "Send copper (%d messengers)" % r["gift_cost"]
	grain_button.text = "Send grain (%d messengers)" % r["grain_cost"]
	var rel := _relation(realm, other)
	if rel.is_empty():
		return
	var lines := ["%s: you think %+d of them, they think %+d of you%s" % [rel["ruler"], roundi(rel["opinion"]),
		roundi(rel["their_opinion"]), " · sworn brothers" if rel["pact"] else ""]]
	lines[0] = lines[0].left(1).to_upper() + lines[0].substr(1)
	for m in rel["memories"].slice(0, 3):
		lines.append(m)
	dip_label.text = "\n".join(lines)
	pact_button.text = "Break the oath" if rel["pact"] else "Offer brotherhood (%d messengers)" % r["pact_cost"]


func _add_chronicle(text: String) -> void:
	chronicle.append(sim.get_date_text() + ": " + text)
	if chronicle.size() > CHRONICLE_LINES:
		chronicle = chronicle.slice(chronicle.size() - CHRONICLE_LINES)
	var shown := chronicle.duplicate()
	shown.reverse()
	chronicle_label.text = "\n".join(shown)


func _drain_events() -> void:
	for e in sim.take_events():
		_add_chronicle(e["text"])


func _process(delta: float) -> void:
	if speed == 0 or sim == null:
		return
	acc += delta
	var stepped := false
	while acc >= STEP_SECONDS:
		acc -= STEP_SECONDS
		sim.advance_days(DAYS_PER_STEP[speed])
		stepped = true
		if not _player_event().is_empty():
			break
	if stepped:
		_refresh()


func _unhandled_input(event: InputEvent) -> void:
	if camera == null:
		return
	if event is InputEventScreenTouch:
		var t := event as InputEventScreenTouch
		if t.pressed:
			touches[t.index] = t.position
		else:
			touches.erase(t.index)
		if touches.size() == 2:
			var p: Array = touches.values()
			pinch_dist = (p[0] as Vector2).distance_to(p[1])
			pinch_zoom = camera.zoom.x
			drag_moved = true          # a pinch is never a tap
	elif event is InputEventScreenDrag:
		var d := event as InputEventScreenDrag
		touches[d.index] = d.position
		if touches.size() == 2 and pinch_dist > 0.0:
			var p: Array = touches.values()
			_set_zoom(pinch_zoom * (p[0] as Vector2).distance_to(p[1]) / pinch_dist)
	elif event is InputEventMagnifyGesture:
		_set_zoom(camera.zoom.x * (event as InputEventMagnifyGesture).factor)
	elif event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP and mb.pressed:
			_set_zoom(camera.zoom.x * 1.15)
		elif mb.button_index == MOUSE_BUTTON_WHEEL_DOWN and mb.pressed:
			_set_zoom(camera.zoom.x / 1.15)
		elif mb.button_index in [MOUSE_BUTTON_RIGHT, MOUSE_BUTTON_MIDDLE]:
			panning = mb.pressed
		elif mb.button_index == MOUSE_BUTTON_LEFT:
			# Left button (or a finger): drag to pan, or press and release in place to select.
			if mb.pressed:
				left_down = true
				drag_moved = false
				press_pos = mb.position
			elif left_down:
				left_down = false
				if not drag_moved:
					var local := map_sprite.to_local(get_global_mouse_position())
					selected = sim.province_at(int(local.x), int(local.y))
					if compact and selected >= 0:
						tabs.current_tab = 0
					_refresh()
	elif event is InputEventMouseMotion:
		var mm := event as InputEventMouseMotion
		# Pointer events arrive in window pixels; the map and interface are scaled by content_scale_factor.
		var scale := get_window().content_scale_factor
		if left_down and not drag_moved and mm.position.distance_to(press_pos) > DRAG_THRESHOLD * scale:
			drag_moved = true
		if panning or (left_down and drag_moved and touches.size() < 2):
			camera.position -= mm.relative / scale / camera.zoom
			_clamp_camera()
	elif event is InputEventKey:
		var key := event as InputEventKey
		if not key.pressed or key.echo:
			return
		match key.keycode:
			KEY_SPACE: _set_speed(0 if speed > 0 else 1)
			KEY_1: _set_speed(1)
			KEY_2: _set_speed(2)
			KEY_3: _set_speed(3)


# The camera never shows past the edge of the painted map.
func _map_size() -> Vector2:
	return background.texture.get_size() if background != null else map_sprite.texture.get_size()


func _min_zoom() -> float:
	var vp := get_viewport().get_visible_rect().size
	var m := _map_size()
	return maxf(vp.x / m.x, vp.y / m.y)


func _set_zoom(z: float) -> void:
	z = clampf(z, _min_zoom(), MAX_ZOOM)
	camera.zoom = Vector2(z, z)
	_clamp_camera()


func _clamp_camera() -> void:
	if camera == null:
		return
	if camera.zoom.x < _min_zoom():
		camera.zoom = Vector2.ONE * _min_zoom()
	var half := get_viewport().get_visible_rect().size / camera.zoom / 2.0
	var m := _map_size()
	camera.position = camera.position.clamp(half, m - half)


# Starts on the playable slice: the Aegean and Anatolia.
func _fit_camera() -> void:
	var vp := get_viewport().get_visible_rect().size
	camera.position = Vector2(1100, 760)
	_set_zoom(minf(0.75, vp.x / 1600.0))


func _set_speed(s: int) -> void:
	if event_serial >= 0 and s > 0:
		return      # answer the event first
	speed = s
	acc = 0.0


func _refresh() -> void:
	date_label.text = sim.get_date_text() + ("" if speed > 0 else "  (paused)")
	_paint_palette()
	map_material.set_shader_parameter("selected_cell", selected + 2 if selected >= 0 else -1)
	_drain_events()
	_update_controls()
	_update_info()
	_show_event()


func _paint_palette() -> void:
	var mode := mode_button.selected
	var owners: PackedInt32Array = sim.get_province_owners()
	var strain: PackedFloat32Array = sim.get_realm_strain()
	var values := PackedFloat32Array()
	var top := 1.0
	match mode:
		2:
			values = sim.get_province_values("grain_store")
			for v in values:
				top = max(top, v)
		3:
			values = sim.get_province_values("unrest")
		4:
			values = sim.get_province_values("climate")
		5:
			values = sim.get_province_values("minority")
	var cultures: Array = []
	var cult := PackedInt32Array()
	var mino := PackedInt32Array()
	if mode == 5:
		cultures = sim.get_cultures()
		cult = sim.get_province_cultures()
		mino = sim.get_province_minority_cultures()

	palette_img.set_pixel(0, 0, Color(0, 0, 0, 0))    # outside the slice (shader leaves it clear)
	palette_img.set_pixel(1, 0, Color(0, 0, 0, 0))    # sea zones (naval layer comes later)
	for p in owners.size():
		var c: Color = NO_REALM_COLOR
		match mode:
			0:
				if owners[p] >= 0:
					c = REALM_COLORS.get(sim.get_realm_info(owners[p])["key"], Color("8f8a7c"))
					c.a = TINT_ALPHA
			1:
				if owners[p] >= 0:
					c = _heat(strain[owners[p]] / 100.0)
			2:
				c = _heat(1.0 - values[p] / top)
			3:
				c = _heat(values[p])
			4:
				c = _heat(1.0 - values[p])
			5:   # the majority's language, shading toward a minority's as it grows
				if cult[p] >= 0:
					c = cultures[cult[p]]["color"]
					if mino[p] >= 0:
						c = c.lerp(cultures[mino[p]]["color"], values[p])
		if mode != 0 and (mode != 1 or owners[p] >= 0):
			c.a = TINT_ALPHA
		palette_img.set_pixel(p + 2, 0, c)
	palette_tex.update(palette_img)


func _heat(t: float) -> Color:
	# 0 = calm green, 0.5 = amber, 1 = crisis red
	t = clamp(t, 0.0, 1.0)
	return Color("5e9156").lerp(Color("d6b23e"), t * 2.0) if t < 0.5 \
		else Color("d6b23e").lerp(Color("a8302a"), (t - 0.5) * 2.0)


func _update_info() -> void:
	if selected < 0:
		info_label.text = "Tap a province."
		return
	var p: Dictionary = sim.get_province_info(selected)
	var lines := PackedStringArray()
	lines.append("%s  (%s)" % [p["name"], p["terrain"]])
	lines.append("Realm: %s" % p["realm_name"])
	lines.append("Farmers %d · Palace staff %d · Artisans %d" % [p["farmers"], p["palace_staff"], p["artisans"]])
	lines.append("Displaced people: %d" % p["displaced"])
	lines.append("Local grain: %d t · Harvest %d%% of normal" % [p["grain_store"], roundi(p["climate"] * 100.0)])
	lines.append("Unrest: %d%%" % roundi(p["unrest"] * 100.0))
	var language: String = p["culture"]
	if p["minority_culture"] != "" and p["minority"] >= 0.005:
		language += " (%d%% %s newcomers)" % [maxi(1, roundi(p["minority"] * 100.0)), p["minority_culture"]]
	lines.append("Language: " + language)
	if p["realm"] >= 0:
		var r: Dictionary = sim.get_realm_info(p["realm"])
		lines.append("")
		lines.append("%s — Strain %d / 100" % [r["name"], roundi(r["strain"])])
		lines.append("%s, aged %d (%s)" % [r["ruler"], r["ruler_age"], ", ".join(r["ruler_traits"])])
		lines.append("Tax %d%% · Rations %d%% · Relief %d%%%s" % [roundi(r["tax_rate"] * 100.0),
			roundi(r["ration"] / r["full_ration"] * 100.0), roundi(r["relief"] * 100.0),
			" (yours)" if r["player"] else ""])
		lines.append("Palace granary %d t" % r["granary"])
		lines.append("Tin %.1f t · Copper %.1f t · Bronze %.1f t" % [r["tin"], r["copper"], r["bronze"]])
		lines.append("Food short %d%% · Bronze short %d%% · Trade disrupted %d%%" % [
			roundi(r["food_shortfall"] * 100.0), roundi(r["bronze_shortfall"] * 100.0),
			roundi(r["trade_disruption"] * 100.0)])
		lines.append("Population lost since its height: %d%%" % roundi(r["decline"] * 100.0))
		if r["shock"] > 0.005:
			lines.append("Shock from raids and disasters: %d%%" % roundi(r["shock"] * 100.0))
	info_label.text = "\n".join(lines)


func _fatal(msg: String) -> void:
	push_error(msg)
	var l := Label.new()
	l.text = msg + "\n\nIs bin/ missing the built extension? See README.md."
	l.position = Vector2(20, 20)
	add_child(l)
