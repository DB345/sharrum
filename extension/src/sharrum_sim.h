// SharrumSim: the Godot-facing wrapper around the engine-independent simulation core.
// GDScript creates one with SharrumSim.new(), loads data, advances time and reads state.
#pragma once

#include <memory>

#include <godot_cpp/classes/image.hpp>
#include <godot_cpp/classes/ref_counted.hpp>
#include <godot_cpp/variant/array.hpp>
#include <godot_cpp/variant/dictionary.hpp>
#include <godot_cpp/variant/packed_float32_array.hpp>
#include <godot_cpp/variant/packed_int32_array.hpp>
#include <godot_cpp/variant/string.hpp>

#include "sharrum/map_index.h"
#include "sharrum/sim.h"

namespace godot {

class SharrumSim : public RefCounted {
    GDCLASS(SharrumSim, RefCounted)

public:
    SharrumSim() = default;
    ~SharrumSim() override = default;

    // Loading. Both return "" on success, otherwise an error message.
    String load_world(const String &data_dir);
    String load_map(const Ref<Image> &province_image, const String &definition_csv);

    // Map: an RG8 image whose pixels hold cell values (0 sea, 1 wasteland, n+2 province n).
    Ref<Image> get_index_image() const;
    int province_at(int x, int y) const;

    // Time.
    void advance_days(int days);
    String get_date_text() const;
    int get_month() const;

    // State.
    int get_province_count() const;
    int get_realm_count() const;
    Dictionary get_province_info(int province) const;
    Dictionary get_realm_info(int realm) const;
    PackedInt32Array get_province_owners() const;
    // Cultures: [{key, name, family, color}], and each province's majority and minority culture (-1 = none).
    Array get_cultures() const;
    PackedInt32Array get_province_cultures() const;
    PackedInt32Array get_province_minority_cultures() const;
    PackedFloat32Array get_realm_strain() const;
    // field: "grain_store", "unrest", "farmers", "displaced", "climate" or "minority"
    PackedFloat32Array get_province_values(const String &field) const;

    // Player. realm -1 = watch only; every other realm is run by the AI.
    void set_player_realm(int realm);
    int get_player_realm() const;
    // Sets a realm's grain tax (0..1), palace ration (tonnes per 1,000 staff a month) and famine relief (0..1).
    // The AI overwrites these each month unless the realm is the player's.
    void set_realm_policy(int realm, float tax_rate, float ration, float relief);
    // Chronicle lines since the last call: [{year, month, realm, other, kind, text}] (other: -1, or a letter's receiver), oldest first. Clears the log.
    Array take_events();

    // Events waiting for the player's choice: [{serial, realm, other (-1 or a letter's writer), title, text, choices: [label, ...], hints: [...]}].
    // Unanswered events are decided as the AI would after a few months, so pause the game while one is open.
    Array get_pending_events() const;
    bool choose_event(int serial, int choice);
    // Fires an event now by its id in events.csv, ignoring its conditions (debugging and tests).
    bool fire_event(const String &id, int realm);

    // Diplomacy, as seen by `realm`'s king: [{realm, name, ruler, opinion, their_opinion, pact, memories: [text]}]
    // for every other realm, best friends first.
    Array get_relations(int realm) const;
    // The player's own diplomacy, paid for in messengers (false, and nothing sent, if short). Gifts are copper in
    // tonnes; a proud king counts them against your stock.
    bool send_gift(int from, int to, float tonnes);
    bool send_grain(int from, int to, float tonnes);
    bool propose_pact(int from, int to);   // true if the other king swears; the messengers are spent either way
    // Decrees: [{key, name, desc, pool, cost, needs_other, available}] for `realm` (available: points and conditions
    // allow it now; for an envoy, towards `other`). enact_decree spends the points and applies it.
    Array get_decrees(int realm, int other = -1) const;
    bool enact_decree(int realm, const String &key, int other = -1);
    void break_pact(int from, int to);

    // Debug and event hooks.
    void start_drought(float lon, float lat, float radius, float severity, int months);

protected:
    static void _bind_methods();

private:
    sharrum::World world_;
    std::unique_ptr<sharrum::Sim> sim_;
    sharrum::MapIndex map_;
};

}  // namespace godot
