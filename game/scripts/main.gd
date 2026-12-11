extends Node2D
## Sharrum prototype: shows the province map, runs the simulation clock and lets you inspect provinces.
## Controls: left-click a province, mouse wheel to zoom, right- or middle-drag to pan,
## space to pause, 1-3 for speed. "Play as" hands one realm's tax, rations and relief to you.

const DAYS_PER_STEP := [0, 1, 5, 20]   # pause, normal, fast, fastest (days per 0.1 s)
const STEP_SECONDS := 0.1
const MAP_MODES := ["Realms", "Strain", "Grain stores", "Unrest", "Drought"]
const REALM_COLORS := {
	"ahhiyawa": Color("5b7fa6"), "wilusa": Color("c9a43a"), "seha": Color("96aa5a"),
	"arzawa": Color("d0813f"), "hatti": Color("a8443a"), "isuwa": Color("786ea0"),
	"mitanni": Color("7d5aa6"), "alashiya": Color("3f8f8a"),
}
const NO_REALM_COLOR := Color(0.55, 0.52, 0.45, 0.18)   # independent lands: barely tinted
const TINT_ALPHA := 0.55
const CHRONICLE_LINES := 10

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

var speed := 0
var acc := 0.0
var selected := -1
var panning := false


func _ready() -> void:
	sim = SharrumSim.new()
	var data_dir := ProjectSettings.globalize_path("res://data")
	var err: String = sim.load_world(data_dir)
	if err != "":
		_fatal("Could not load the world: " + err)
		return
	var map_img := Image.load_from_file(ProjectSettings.globalize_path("res://data/map/provinces.png"))
	if map_img == null:
		_fatal("Could not read data/map/provinces.png")
		return
	err = sim.load_map(map_img, data_dir.path_join("map/definition.csv"))
	if err != "":
		_fatal("Could not load the map: " + err)
		return
	_build_map()
	_build_ui()
	_refresh()


func _build_map() -> void:
	var index_img: Image = sim.get_index_image()
	var painting := Image.load_from_file(ProjectSettings.globalize_path("res://data/map/background.jpg"))
	if painting != null:
		background = Sprite2D.new()
		background.centered = false
		background.texture = ImageTexture.create_from_image(painting)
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
	camera.position = Vector2(1100, 740)   # centre of the playable slice
	camera.zoom = Vector2(0.75, 0.75)
	add_child(camera)
	camera.make_current()


func _build_ui() -> void:
	var layer := CanvasLayer.new()
	add_child(layer)

	var bar := HBoxContainer.new()
	bar.position = Vector2(12, 10)
	bar.add_theme_constant_override("separation", 10)
	layer.add_child(bar)

	date_label = Label.new()
	date_label.custom_minimum_size = Vector2(190, 0)
	date_label.add_theme_font_size_override("font_size", 20)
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
	drought.text = "Debug: drought over Anatolia"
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

	var panel := PanelContainer.new()
	panel.position = Vector2(12, 60)
	panel.custom_minimum_size = Vector2(330, 0)
	layer.add_child(panel)
	info_label = Label.new()
	info_label.text = "Click a province."
	panel.add_child(info_label)


func _build_controls(layer: CanvasLayer) -> void:
	ctl_panel = PanelContainer.new()
	ctl_panel.set_anchors_and_offsets_preset(Control.PRESET_TOP_RIGHT)
	ctl_panel.grow_horizontal = Control.GROW_DIRECTION_BEGIN
	ctl_panel.offset_top = 60
	ctl_panel.offset_right = -12
	ctl_panel.custom_minimum_size = Vector2(360, 0)
	ctl_panel.visible = false
	layer.add_child(ctl_panel)
	var box := VBoxContainer.new()
	ctl_panel.add_child(box)
	ctl_title = Label.new()
	ctl_title.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	box.add_child(ctl_title)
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
		box.add_child(line)
		sliders.append(slider)
		values.append(value)
	tax_slider = sliders[0]
	ration_slider = sliders[1]
	relief_slider = sliders[2]
	tax_value = values[0]
	ration_value = values[1]
	relief_value = values[2]
	ctl_stats = Label.new()
	box.add_child(ctl_stats)


func _build_chronicle(layer: CanvasLayer) -> void:
	var panel := PanelContainer.new()
	panel.set_anchors_and_offsets_preset(Control.PRESET_BOTTOM_LEFT)
	panel.grow_vertical = Control.GROW_DIRECTION_BEGIN
	panel.offset_left = 12
	panel.offset_bottom = -12
	panel.custom_minimum_size = Vector2(480, 0)
	layer.add_child(panel)
	chronicle_label = Label.new()
	chronicle_label.autowrap_mode = TextServer.AUTOWRAP_WORD_SMART
	chronicle_label.custom_minimum_size = Vector2(480, 0)
	chronicle_label.text = "Chronicle"
	panel.add_child(chronicle_label)


func _on_play_as(index: int) -> void:
	var realm := play_button.get_item_id(index) - 1
	sim.set_player_realm(realm)
	if realm >= 0:
		var r: Dictionary = sim.get_realm_info(realm)
		_add_chronicle("You now rule %s in the name of %s." % [r["name"], r["ruler"]])
	ctl_panel.visible = realm >= 0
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
	if stepped:
		_refresh()


func _unhandled_input(event: InputEvent) -> void:
	if camera == null:
		return
	if event is InputEventMouseButton:
		var mb := event as InputEventMouseButton
		if mb.button_index == MOUSE_BUTTON_WHEEL_UP and mb.pressed:
			camera.zoom = (camera.zoom * 1.15).clamp(Vector2(0.3, 0.3), Vector2(8, 8))
		elif mb.button_index == MOUSE_BUTTON_WHEEL_DOWN and mb.pressed:
			camera.zoom = (camera.zoom / 1.15).clamp(Vector2(0.3, 0.3), Vector2(8, 8))
		elif mb.button_index in [MOUSE_BUTTON_RIGHT, MOUSE_BUTTON_MIDDLE]:
			panning = mb.pressed
		elif mb.button_index == MOUSE_BUTTON_LEFT and mb.pressed:
			var local := map_sprite.to_local(get_global_mouse_position())
			selected = sim.province_at(int(local.x), int(local.y))
			_refresh()
	elif event is InputEventMouseMotion and panning:
		camera.position -= (event as InputEventMouseMotion).relative / camera.zoom
	elif event is InputEventKey:
		var key := event as InputEventKey
		if not key.pressed or key.echo:
			return
		match key.keycode:
			KEY_SPACE: _set_speed(0 if speed > 0 else 1)
			KEY_1: _set_speed(1)
			KEY_2: _set_speed(2)
			KEY_3: _set_speed(3)


func _set_speed(s: int) -> void:
	speed = s
	acc = 0.0


func _refresh() -> void:
	date_label.text = sim.get_date_text() + ("" if speed > 0 else "  (paused)")
	_paint_palette()
	map_material.set_shader_parameter("selected_cell", selected + 2 if selected >= 0 else -1)
	_drain_events()
	_update_controls()
	_update_info()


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
		info_label.text = "Click a province."
		return
	var p: Dictionary = sim.get_province_info(selected)
	var lines := PackedStringArray()
	lines.append("%s  (%s)" % [p["name"], p["terrain"]])
	lines.append("Realm: %s" % p["realm_name"])
	lines.append("Farmers %d · Palace staff %d · Artisans %d" % [p["farmers"], p["palace_staff"], p["artisans"]])
	lines.append("Displaced people: %d" % p["displaced"])
	lines.append("Local grain: %d t · Harvest %d%% of normal" % [p["grain_store"], roundi(p["climate"] * 100.0)])
	lines.append("Unrest: %d%%" % roundi(p["unrest"] * 100.0))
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
		lines.append("Population lost since 1350 BCE: %d%%" % roundi(r["decline"] * 100.0))
	info_label.text = "\n".join(lines)


func _fatal(msg: String) -> void:
	push_error(msg)
	var l := Label.new()
	l.text = msg + "\n\nIs bin/ missing the built extension? See README.md."
	l.position = Vector2(20, 20)
	add_child(l)
