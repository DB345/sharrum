#include "sharrum_sim.h"

#include <cmath>
#include <algorithm>
#include <string>
#include <vector>

#include <godot_cpp/classes/file_access.hpp>
#include <godot_cpp/core/class_db.hpp>
#include <godot_cpp/variant/color.hpp>
#include <godot_cpp/variant/packed_byte_array.hpp>
#include <godot_cpp/variant/packed_string_array.hpp>

namespace godot {

namespace {
std::string to_std(const String &s) { return std::string(s.utf8().get_data()); }
String to_godot(const std::string &s) { return String::utf8(s.c_str()); }

const char *terrain_name(sharrum::Terrain t) {
    static const char *names[] = {"Plains", "Hills", "Mountains", "Desert", "River valley", "Coastal", "Marsh"};
    int i = static_cast<int>(t);
    return (i >= 0 && i < static_cast<int>(sharrum::Terrain::Count)) ? names[i] : "Unknown";
}
}  // namespace

void SharrumSim::_bind_methods() {
    ClassDB::bind_method(D_METHOD("load_world", "data_dir"), &SharrumSim::load_world);
    ClassDB::bind_method(D_METHOD("load_map", "province_image", "definition_csv"), &SharrumSim::load_map);
    ClassDB::bind_method(D_METHOD("get_index_image"), &SharrumSim::get_index_image);
    ClassDB::bind_method(D_METHOD("province_at", "x", "y"), &SharrumSim::province_at);
    ClassDB::bind_method(D_METHOD("advance_days", "days"), &SharrumSim::advance_days);
    ClassDB::bind_method(D_METHOD("get_date_text"), &SharrumSim::get_date_text);
    ClassDB::bind_method(D_METHOD("get_month"), &SharrumSim::get_month);
    ClassDB::bind_method(D_METHOD("get_province_count"), &SharrumSim::get_province_count);
    ClassDB::bind_method(D_METHOD("get_realm_count"), &SharrumSim::get_realm_count);
    ClassDB::bind_method(D_METHOD("get_province_info", "province"), &SharrumSim::get_province_info);
    ClassDB::bind_method(D_METHOD("get_realm_info", "realm"), &SharrumSim::get_realm_info);
    ClassDB::bind_method(D_METHOD("get_province_owners"), &SharrumSim::get_province_owners);
    ClassDB::bind_method(D_METHOD("get_cultures"), &SharrumSim::get_cultures);
    ClassDB::bind_method(D_METHOD("get_province_cultures"), &SharrumSim::get_province_cultures);
    ClassDB::bind_method(D_METHOD("get_province_minority_cultures"), &SharrumSim::get_province_minority_cultures);
    ClassDB::bind_method(D_METHOD("get_realm_strain"), &SharrumSim::get_realm_strain);
    ClassDB::bind_method(D_METHOD("get_province_values", "field"), &SharrumSim::get_province_values);
    ClassDB::bind_method(D_METHOD("set_player_realm", "realm"), &SharrumSim::set_player_realm);
    ClassDB::bind_method(D_METHOD("get_player_realm"), &SharrumSim::get_player_realm);
    ClassDB::bind_method(D_METHOD("set_realm_policy", "realm", "tax_rate", "ration", "relief"),
                         &SharrumSim::set_realm_policy);
    ClassDB::bind_method(D_METHOD("take_events"), &SharrumSim::take_events);
    ClassDB::bind_method(D_METHOD("get_pending_events"), &SharrumSim::get_pending_events);
    ClassDB::bind_method(D_METHOD("choose_event", "serial", "choice"), &SharrumSim::choose_event);
    ClassDB::bind_method(D_METHOD("fire_event", "id", "realm"), &SharrumSim::fire_event);
    ClassDB::bind_method(D_METHOD("get_relations", "realm"), &SharrumSim::get_relations);
    ClassDB::bind_method(D_METHOD("send_gift", "from", "to", "tonnes"), &SharrumSim::send_gift);
    ClassDB::bind_method(D_METHOD("send_grain", "from", "to", "tonnes"), &SharrumSim::send_grain);
    ClassDB::bind_method(D_METHOD("propose_pact", "from", "to"), &SharrumSim::propose_pact);
    ClassDB::bind_method(D_METHOD("break_pact", "from", "to"), &SharrumSim::break_pact);
    ClassDB::bind_method(D_METHOD("get_decrees", "realm", "other"), &SharrumSim::get_decrees, DEFVAL(-1));
    ClassDB::bind_method(D_METHOD("enact_decree", "realm", "key", "other"), &SharrumSim::enact_decree, DEFVAL(-1));
    ClassDB::bind_method(D_METHOD("start_drought", "lon", "lat", "radius", "severity", "months"),
                         &SharrumSim::start_drought);
}

namespace {
// Reads through Godot, so res:// paths work in exported games (where data lives in the .pck) as well as
// ordinary paths on disk.
bool read_godot_file(const String &path, std::string &contents) {
    if (!FileAccess::file_exists(path)) return false;
    PackedByteArray bytes = FileAccess::get_file_as_bytes(path);
    contents.assign(reinterpret_cast<const char *>(bytes.ptr()), static_cast<size_t>(bytes.size()));
    return true;
}
}  // namespace

String SharrumSim::load_world(const String &data_dir) {
    world_ = sharrum::World{};
    sim_.reset();
    std::string err = sharrum::load_world(
        [&data_dir](const std::string &name, std::string &contents) {
            return read_godot_file(data_dir.path_join(to_godot(name)), contents);
        },
        world_);
    if (!err.empty()) return to_godot(err);
    sim_ = std::make_unique<sharrum::Sim>(world_);
    return "";
}

String SharrumSim::load_map(const Ref<Image> &province_image, const String &definition_csv) {
    if (province_image.is_null()) return "province image is missing";
    if (!sim_) return "load_world must succeed before load_map";
    Ref<Image> rgb;
    rgb.instantiate();
    rgb->copy_from(province_image);  // work on a copy; the caller's image is untouched
    rgb->clear_mipmaps();
    rgb->decompress();
    rgb->convert(Image::FORMAT_RGB8);
    PackedByteArray bytes = rgb->get_data();
    std::string text;
    if (!read_godot_file(definition_csv, text)) return "cannot open " + definition_csv;
    std::string err = sharrum::build_map_index_from_text(world_, text, bytes.ptr(), rgb->get_width(),
                                                         rgb->get_height(), map_);
    return to_godot(err);
}

Ref<Image> SharrumSim::get_index_image() const {
    PackedByteArray bytes;
    bytes.resize(static_cast<int64_t>(map_.cell.size()) * 2);
    uint8_t *out = bytes.ptrw();
    for (size_t i = 0; i < map_.cell.size(); ++i) {
        out[i * 2] = static_cast<uint8_t>(map_.cell[i] & 0xFF);
        out[i * 2 + 1] = static_cast<uint8_t>(map_.cell[i] >> 8);
    }
    return Image::create_from_data(map_.width, map_.height, false, Image::FORMAT_RG8, bytes);
}

int SharrumSim::province_at(int x, int y) const { return map_.province_at(x, y); }

void SharrumSim::advance_days(int days) {
    if (sim_) sim_->run_days(days);
}

String SharrumSim::get_date_text() const {
    const auto &c = world_.cal;
    int year = c.year < 0 ? -c.year : c.year;
    return String::num_int64(year) + (c.year < 0 ? " BCE" : " CE") + ", month " + String::num_int64(c.month() + 1);
}

int SharrumSim::get_month() const { return world_.cal.year * 12 + world_.cal.month(); }

int SharrumSim::get_province_count() const { return static_cast<int>(world_.prov.size()); }
int SharrumSim::get_realm_count() const { return static_cast<int>(world_.realm.size()); }

Dictionary SharrumSim::get_province_info(int p) const {
    Dictionary d;
    const auto &P = world_.prov;
    if (p < 0 || p >= static_cast<int>(P.size())) return d;
    d["name"] = to_godot(P.name[p]);
    d["realm"] = P.owner[p] == sharrum::kNoRealm ? -1 : static_cast<int>(P.owner[p]);
    d["realm_name"] = P.owner[p] == sharrum::kNoRealm ? String("Independent tribes")
                                                       : to_godot(world_.realm.name[P.owner[p]]);
    d["terrain"] = String(terrain_name(P.terrain[p]));
    d["farmers"] = P.farmers[p];
    d["palace_staff"] = P.palace_staff[p];
    d["artisans"] = P.artisans[p];
    d["displaced"] = P.displaced[p];
    d["grain_store"] = P.grain_store[p];
    d["unrest"] = P.unrest[p];
    d["climate"] = P.climate_mult[p];
    d["land_cap"] = P.land_cap[p];
    d["palace"] = P.has_palace[p] != 0;
    d["port"] = P.has_port[p] != 0;
    auto culture_name = [this](sharrum::CultureId c) {
        return c < world_.cultures.size() ? to_godot(world_.cultures[c].name) : String("");
    };
    d["culture"] = culture_name(P.culture[p]);
    d["minority_culture"] = culture_name(P.minority_culture[p]);
    d["minority"] = P.minority[p];
    return d;
}

Dictionary SharrumSim::get_realm_info(int r) const {
    Dictionary d;
    const auto &R = world_.realm;
    if (r < 0 || r >= static_cast<int>(R.size())) return d;
    d["key"] = to_godot(R.key[r]);
    d["name"] = to_godot(R.name[r]);
    d["strain"] = R.strain[r];
    d["granary"] = R.granary[r];
    d["tin"] = R.tin[r];
    d["copper"] = R.copper[r];
    d["bronze"] = R.bronze[r];
    d["food_shortfall"] = R.food_shortfall[r];
    d["bronze_shortfall"] = R.bronze_shortfall[r];
    d["ration_shortfall"] = R.ration_shortfall[r];
    d["trade_disruption"] = R.trade_disruption[r];
    d["avg_unrest"] = R.avg_unrest[r];
    d["decline"] = R.decline[r];
    d["tax_rate"] = R.tax_rate[r];
    d["ration"] = R.ration[r];
    d["relief"] = R.relief[r];
    d["austerity"] = R.austerity[r];
    d["shock"] = R.shock[r];
    d["player"] = R.player[r] != 0;
    d["full_ration"] = sim_ ? sim_->tuning().full_ration : 18.0f;
    const sharrum::Ruler &k = R.ruler[r];
    d["ruler"] = to_godot(world_.ruler_title(static_cast<sharrum::RealmId>(r)));
    d["ruler_age"] = k.age;
    PackedStringArray traits;
    for (sharrum::Trait t : k.traits)
        if (t != sharrum::Trait::None) traits.push_back(String(sharrum::kTraitNames[static_cast<int>(t)]));
    d["ruler_traits"] = traits;
    // the king's points: {tablets: {points, gain, skill}, messengers: ..., chariots: ...}
    Dictionary pools;
    for (int i = 0; i < sharrum::kPools; ++i) {
        Dictionary p;
        p["points"] = R.points[r][i];
        p["gain"] = sim_ ? sim_->points_gain(static_cast<sharrum::RealmId>(r), static_cast<sharrum::Pool>(i)) : 0.f;
        p["skill"] = k.skill[i];
        pools[sharrum::kPoolNames[i]] = p;
    }
    d["pools"] = pools;
    d["guard"] = R.guard[r];
    if (sim_) {
        d["gift_cost"] = sim_->tuning().gift_cost;
        d["grain_cost"] = sim_->tuning().grain_cost;
        d["pact_cost"] = sim_->tuning().pact_cost;
    }
    return d;
}

PackedInt32Array SharrumSim::get_province_owners() const {
    PackedInt32Array a;
    a.resize(static_cast<int64_t>(world_.prov.size()));
    for (size_t p = 0; p < world_.prov.size(); ++p)
        a[p] = world_.prov.owner[p] == sharrum::kNoRealm ? -1 : static_cast<int32_t>(world_.prov.owner[p]);
    return a;
}

Array SharrumSim::get_cultures() const {
    Array out;
    for (const auto &c : world_.cultures) {
        Dictionary d;
        d["key"] = to_godot(c.key);
        d["name"] = to_godot(c.name);
        d["family"] = to_godot(c.family);
        d["color"] = Color(((c.color >> 16) & 0xFF) / 255.0f, ((c.color >> 8) & 0xFF) / 255.0f, (c.color & 0xFF) / 255.0f);
        out.push_back(d);
    }
    return out;
}

namespace {
PackedInt32Array culture_array(const std::vector<sharrum::CultureId> &v) {
    PackedInt32Array a;
    a.resize(static_cast<int64_t>(v.size()));
    for (size_t p = 0; p < v.size(); ++p) a[p] = v[p] == sharrum::kNoCulture ? -1 : static_cast<int32_t>(v[p]);
    return a;
}
}  // namespace

PackedInt32Array SharrumSim::get_province_cultures() const { return culture_array(world_.prov.culture); }
PackedInt32Array SharrumSim::get_province_minority_cultures() const { return culture_array(world_.prov.minority_culture); }

PackedFloat32Array SharrumSim::get_realm_strain() const {
    PackedFloat32Array a;
    a.resize(static_cast<int64_t>(world_.realm.size()));
    for (size_t r = 0; r < world_.realm.size(); ++r) a[r] = world_.realm.strain[r];
    return a;
}

PackedFloat32Array SharrumSim::get_province_values(const String &field) const {
    const auto &P = world_.prov;
    const std::vector<float> *src = nullptr;
    if (field == "grain_store") src = &P.grain_store;
    else if (field == "unrest") src = &P.unrest;
    else if (field == "farmers") src = &P.farmers;
    else if (field == "displaced") src = &P.displaced;
    else if (field == "climate") src = &P.climate_mult;
    else if (field == "minority") src = &P.minority;
    PackedFloat32Array a;
    if (!src) return a;
    a.resize(static_cast<int64_t>(src->size()));
    for (size_t i = 0; i < src->size(); ++i) a[i] = (*src)[i];
    return a;
}

void SharrumSim::set_player_realm(int realm) {
    if (!sim_) return;
    for (size_t r = 0; r < world_.realm.size(); ++r)
        sim_->set_player(static_cast<sharrum::RealmId>(r), static_cast<int>(r) == realm);
}

int SharrumSim::get_player_realm() const {
    for (size_t r = 0; r < world_.realm.size(); ++r)
        if (world_.realm.player[r]) return static_cast<int>(r);
    return -1;
}

void SharrumSim::set_realm_policy(int realm, float tax_rate, float ration, float relief) {
    auto &R = world_.realm;
    if (realm < 0 || realm >= static_cast<int>(R.size())) return;
    R.tax_rate[realm] = std::clamp(tax_rate, 0.0f, 1.0f);
    R.ration[realm] = std::max(ration, 0.0f);
    R.relief[realm] = std::clamp(relief, 0.0f, 1.0f);
}

Array SharrumSim::take_events() {
    Array out;
    for (const auto &e : world_.events) {
        Dictionary d;
        d["year"] = e.year;
        d["month"] = e.day / 30 + 1;
        d["realm"] = e.realm == sharrum::kNoRealm ? -1 : static_cast<int>(e.realm);
        d["other"] = e.other == sharrum::kNoRealm ? -1 : static_cast<int>(e.other);
        d["kind"] = static_cast<int>(e.kind);
        d["text"] = to_godot(e.text);
        out.push_back(d);
    }
    world_.events.clear();
    return out;
}

namespace {
// "granary*0.6" -> "granary -40%"; "unrest+0.15" -> "unrest +15%"; "granary+1500" -> "granary +1500 t".
std::string describe(const sharrum::EvEffect &f) {
    using sharrum::EvTarget;
    static const char *names[] = {"granary", "tin", "copper", "bronze", "unrest", "farmers", "palace staff",
                                  "artisans", "trade links", "shock", "grain tax", "bronze needed", "drought",
                                  "granary to the villages"};
    const std::string name = names[static_cast<int>(f.target)];
    auto pct = [](float v) { int p = static_cast<int>(std::lround(v * 100.f)); return (p >= 0 ? "+" : "") + std::to_string(p) + "%"; };
    switch (f.target) {
        case EvTarget::Drought: return "drought";
        case EvTarget::Feed: return std::to_string(static_cast<int>(std::lround(f.value * 100.f))) + "% of the granary to the villages";
        default: break;
    }
    if (f.op == '*') return name + " " + pct(f.value - 1.f);
    const bool tonnes = f.target == EvTarget::Granary || f.target == EvTarget::Tin || f.target == EvTarget::Copper ||
                        f.target == EvTarget::Bronze;
    if (tonnes) return name + " " + (f.value >= 0 ? "+" : "") + std::to_string(static_cast<int>(std::lround(f.value))) + " t";
    return name + " " + pct(f.value);
}
}  // namespace

Array SharrumSim::get_pending_events() const {
    Array out;
    if (!sim_) return out;
    for (const auto &pe : world_.pending) {
        const sharrum::EventDef &e = world_.event_defs[pe.def];
        Dictionary d;
        d["serial"] = pe.serial;
        d["realm"] = static_cast<int>(pe.realm);
        d["other"] = pe.other == sharrum::kNoRealm ? -1 : static_cast<int>(pe.other);
        d["title"] = to_godot(sim_->fill(e.title, pe.realm, pe.other));
        d["text"] = to_godot(sim_->fill(e.text, pe.realm, pe.other));
        Array labels, hints;
        for (const auto &c : e.choices) {
            labels.push_back(to_godot(c.label));
            std::string h;
            for (const auto &f : c.effects) h += (h.empty() ? "" : ", ") + describe(f);
            hints.push_back(to_godot(h));
        }
        d["choices"] = labels;
        d["hints"] = hints;   // what each choice does, e.g. "granary +1500 t, shock +15%"
        out.push_back(d);
    }
    return out;
}

Array SharrumSim::get_relations(int realm) const {
    Array out;
    const int n = static_cast<int>(world_.realm.size());
    if (!sim_ || realm < 0 || realm >= n) return out;
    const auto a = static_cast<sharrum::RealmId>(realm);
    std::vector<std::pair<float, int>> order;
    for (int b = 0; b < n; ++b)
        if (b != realm) order.push_back({-sim_->opinion(a, static_cast<sharrum::RealmId>(b)), b});
    std::sort(order.begin(), order.end());
    for (auto [neg, b] : order) {
        const auto bb = static_cast<sharrum::RealmId>(b);
        Dictionary d;
        d["realm"] = b;
        d["name"] = to_godot(world_.realm.name[bb]);
        d["ruler"] = to_godot(world_.ruler_title(bb));
        d["opinion"] = -neg;
        d["their_opinion"] = sim_->opinion(bb, a);
        d["pact"] = world_.has_pact(a, bb);
        Array mem;   // what each king remembers of the other, strongest first
        for (const auto &m : world_.memories) {
            const bool ours = m.holder == a && m.about == bb, theirs = m.holder == bb && m.about == a;
            if (!ours && !theirs) continue;
            const auto v = static_cast<int>(std::lround(m.value));
            mem.push_back(to_godot((ours ? "You remember " : "They remember ") + world_.memory_kinds[m.kind].name +
                                   " (" + (v >= 0 ? "+" : "") + std::to_string(v) + ")"));
        }
        d["memories"] = mem;
        out.push_back(d);
    }
    return out;
}

namespace {
bool two_realms(const sharrum::World &w, int a, int b) {
    const int n = static_cast<int>(w.realm.size());
    return a >= 0 && b >= 0 && a < n && b < n && a != b;
}
}  // namespace

bool SharrumSim::send_gift(int from, int to, float tonnes) {
    return sim_ && two_realms(world_, from, to) &&
           sim_->court_gift(static_cast<sharrum::RealmId>(from), static_cast<sharrum::RealmId>(to), tonnes);
}
bool SharrumSim::send_grain(int from, int to, float tonnes) {
    return sim_ && two_realms(world_, from, to) &&
           sim_->court_grain(static_cast<sharrum::RealmId>(from), static_cast<sharrum::RealmId>(to), tonnes);
}
bool SharrumSim::propose_pact(int from, int to) {
    return sim_ && two_realms(world_, from, to) &&
           sim_->court_pact(static_cast<sharrum::RealmId>(from), static_cast<sharrum::RealmId>(to));
}

Array SharrumSim::get_decrees(int realm, int other) const {
    Array out;
    if (!sim_ || realm < 0 || realm >= static_cast<int>(world_.realm.size())) return out;
    const auto o = other < 0 ? sharrum::kNoRealm : static_cast<sharrum::RealmId>(other);
    for (size_t i = 0; i < world_.decrees.size(); ++i) {
        const auto &e = world_.decrees[i];
        Dictionary d;
        d["key"] = to_godot(e.key);
        d["name"] = to_godot(e.name);
        d["desc"] = to_godot(e.desc);
        d["pool"] = String(sharrum::kPoolNames[static_cast<int>(e.pool)]);
        d["cost"] = e.cost;
        d["needs_other"] = e.needs_other;
        d["available"] = sim_->can_enact(static_cast<sharrum::RealmId>(realm), i, o);
        out.push_back(d);
    }
    return out;
}

bool SharrumSim::enact_decree(int realm, const String &key, int other) {
    if (!sim_ || realm < 0 || realm >= static_cast<int>(world_.realm.size())) return false;
    return sim_->enact(static_cast<sharrum::RealmId>(realm), key.utf8().get_data(),
                       other < 0 ? sharrum::kNoRealm : static_cast<sharrum::RealmId>(other));
}
void SharrumSim::break_pact(int from, int to) {
    if (sim_ && two_realms(world_, from, to))
        sim_->break_pact(static_cast<sharrum::RealmId>(from), static_cast<sharrum::RealmId>(to));
}

bool SharrumSim::choose_event(int serial, int choice) { return sim_ && sim_->choose(serial, choice); }

bool SharrumSim::fire_event(const String &id, int realm) {
    if (!sim_ || realm < 0 || realm >= static_cast<int>(world_.realm.size())) return false;
    return sim_->fire_event(id.utf8().get_data(), static_cast<sharrum::RealmId>(realm));
}

void SharrumSim::start_drought(float lon, float lat, float radius, float severity, int months) {
    if (sim_) sim_->start_drought(lon, lat, radius, severity, months);
}

}  // namespace godot
