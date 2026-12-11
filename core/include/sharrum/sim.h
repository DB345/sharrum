// Sharrum simulation core — systems and the tick loop.
#pragma once
#include <functional>
#include <string>
#include "sharrum/world.h"

namespace sharrum {

// Tunables, kept in one place so the balancing spreadsheet can drive them later.
struct Tuning {
    float ration_per_1000_pop = 18.0f;     // tonnes of grain eaten per 1,000 people per month
    float bronze_need_per_1000_artisans = 2.0f;
    float tin_to_bronze = 0.10f;           // ~1 part tin to 9 parts copper
    float tin_income_per_source = 6.0f;    // tonnes of tin entering each tin-road realm per month
    float tin_cargo_share = 0.05f;         // share of a link's capacity that can be tin (it's a small, precious cargo)
    float metal_reserve_months = 12.f;     // tin and copper a realm keeps, in months of its smiths' need;
    float metal_export_rate = 0.1f;        // ... the share of anything above that traded away each month
    float unrest_from_hunger = 0.25f;      // added per month at total shortfall
    float unrest_decay = 0.04f;
    float flee_rate = 0.03f;               // share of hungry farmers who leave per month
    float settle_rate = 0.04f;             // share of displaced people who take up farming per month
                                           // (where there is food, or free land to farm)
    float famine_rate = 0.02f;             // share of hungry people who die per month
    float growth_rate = 0.0008f;           // monthly growth while stores hold 2+ months (~1% a year)
    float resettle_rate = 0.0004f;         // settlers per month as a share of land capacity
    float land_cap_mult = 1.3f;            // land capacity = starting farmers x this
    float over_cap_yield = 0.3f;           // yield of each farmer beyond capacity
    float best_land_bonus = 0.1f;          // extra yield per farmer on empty land, falling to 0 at capacity:
                                           // fewer farmers work only the best fields
    float spoil_local = 0.02f;             // village stores lost per month
    float spoil_granary = 0.03f;           // palace granary lost per month
    float relief_rate = 0.15f;             // default share of the granary a palace sends out as relief per month
    float relief_reserve = 0.25f;          // years of staff rations the palace keeps back
    float link_recovery = 0.01f;           // trade link health regained per month (a wrecked route takes ~8 years)
    float drought_chance_per_month = 0.02f;
    float aridity_peak = 0.25f;            // harvest loss at the height of the Late Bronze Age dry period
    // Strain weights (the parts add to more than 100: a realm needs most of them at once to reach it)
    float strain_w_food = 40, strain_w_bronze = 20, strain_w_ration = 15,
          strain_w_trade = 15, strain_w_unrest = 25, strain_w_decline = 30;
    float collapse_threshold = 70.0f;      // Strain above this: "The Palace Falls" (events.csv uses strain>70)
    float bronze_unrest = 0.03f;           // unrest per month at a total bronze shortage (idle smiths, no tools)

    // Palace staff and austerity
    float full_ration = 18.0f;             // tonnes per 1,000 palace staff per month that counts as no austerity
    float staff_leave_rate = 0.05f;        // share of staff who leave per month at total ration gap
    float ration_gap_unrest = 0.05f;       // unrest per month at total ration gap
    float austerity_leave = 0.3f;          // weight of austerity (cut rations) in staff leaving
    float austerity_unrest = 0.3f;         // ... in unrest
    float austerity_strain = 0.4f;         // ... in the Strain ration term

    // Rulers and succession (checked once a year, on the first day)
    float death_risk_young = 0.01f;        // yearly death risk up to death_risk_age
    float death_risk_age = 35.f;
    float death_risk_per_year = 0.008f;    // added per year of age past death_risk_age
    float death_risk_max = 0.5f;
    int heir_age_min = 18, heir_age_span = 17;  // heirs take the throne aged 18..34

    // AI policy (Personality Engine, first pass): targets, then a smoothed step toward them each month
    float ai_tax_base = 0.20f;
    float ai_tax_ambitious = 0.05f, ai_tax_builder = 0.04f, ai_tax_cautious = 0.03f, ai_tax_generous = -0.05f;
    float ai_crisis_at = 0.05f;            // food shortfall (before relief) or unrest that counts as a crisis
    float ai_crisis_tax_cut = 0.10f;       // tax cut at a full crisis (reached at 1/3 crisis)
    float ai_crisis_scale = 3.f;
    float ai_cut_generous = 1.5f, ai_cut_proud = 0.5f;  // proud or ambitious rulers cut taxes less
    float ai_tax_min = 0.08f, ai_tax_max = 0.35f;
    float ai_relief_generous = 0.10f, ai_relief_pious = 0.05f, ai_relief_paranoid = -0.05f,
          ai_relief_ambitious = -0.03f;
    float ai_ration_cut_months = 6.f;      // cut rations when the granary holds fewer months than this
    float ai_ration_cut_months_cautious = 12.f;
    float ai_ration_cut = 0.70f, ai_ration_cut_proud = 0.90f;      // as a share of full_ration
    float ai_ration_famine_months = 2.f;
    float ai_ration_famine = 0.55f, ai_ration_famine_proud = 0.80f;
    float ai_tax_step = 0.10f, ai_relief_step = 0.10f, ai_ration_step = 0.15f;  // share of the gap closed per month
    float ai_note_ration_cut = 0.85f, ai_note_ration_restored = 0.97f;        // chronicle thresholds (x full_ration)
    float ai_note_tax_light = 0.15f, ai_note_tax_reset = 0.18f;

    // Culture and language
    float flee_related = 0.6f;             // how readily refugees go to a neighbour of a related language (same = 1)
    float flee_foreign = 0.25f;            // ... of an unrelated language
    float assimilate_related = 0.01f;      // share of a minority that takes up the majority's related language per month
    float assimilate_foreign = 0.003f;     // ... an unrelated language (a minority lasts for generations)
    float minority_unrest = 0.01f;         // unrest per month from an unrelated minority making up all the people
    float minority_unrest_hunger = 0.1f;   // ... extra at total hunger: newcomers are blamed when food runs short
    float culture_shift_at = 0.5f;         // a minority this large becomes the majority: the province changes language
    float minority_min = 0.002f;           // below this the minority has merged in

    // Diplomacy (checked every third month; treaties and gifts once a year)
    float pact_opinion = 20.f;             // opinion bonus between treaty partners
    float same_culture_opinion = 10.f, related_culture_opinion = 5.f;
    float paranoid_opinion = -10.f, generous_opinion = 5.f;   // the holder's traits colour every opinion
    float pact_propose_at = 35.f;          // an AI king offers brotherhood above this opinion...
    float pact_accept_at = 25.f;           // ... and accepts it above this one
    float pact_break_at = -15.f, pact_break_at_pious = -40.f;
    float pact_link_recovery = 2.f;        // a treaty partner's trade route recovers this many times faster
    float gift_chance = 0.08f;             // per year, for a king with a full granary (generous x2, paranoid x0.5)
    // Greeting gifts are copper (Alashiya sent Pharaoh 500 talents, EA 35), as a share of the giver's stock.
    float gift_share = 0.1f, gift_share_generous = 0.2f, gift_share_stingy = 0.04f;  // stingy: ambitious or paranoid
    float gift_insults_below = 0.07f;      // a proud king takes a gift below this share of the giver's copper as an insult
    float gift_opinion = 8.f, gift_opinion_lavish = 12.f, insult_opinion = -12.f, grain_aid_opinion = 25.f;
    float talents_per_tonne = 33.f;        // a talent was about 30 kg
    float gift_min_granary_months = 12.f;
    float aid_ask_food_raw = 0.15f;        // a king asks for grain when this hungry...
    float aid_ask_granary_months = 4.f;    // ... and his granary holds fewer months than this
    int aid_ask_cooldown_years = 2;
    float aid_giver_min_months = 6.f;      // only realms with this much in store are asked
    float aid_ask_min_opinion = -10.f;     // nobody begs from an enemy

    // Events
    float strain_w_shock = 35.f;           // Strain at full shock
    float shock_decay = 0.01f;             // shock lost per month
    float lean_food_raw = 0.10f;           // a month counts as lean above this food shortfall (before relief)
    int lean_months_for_year = 4;          // lean months that make a lean year
    int event_timeout_months = 6;          // an unanswered player event is decided as the AI would
    float event_drought_radius = 3.f;      // "drought=<severity>" effect: a drought cell over the capital
    int event_drought_months = 12;
    float event_ai_min_weight = 0.05f;     // a choice's AI weight never falls below this

    // The king's points (Pool): each month a pool gains points_base + the king's skill, up to points_cap.
    float points_base = 1.f;
    float points_cap = 300.f;
    float points_start = 50.f;             // in each pool at the start
    float gift_cost = 15.f, grain_cost = 15.f, pact_cost = 60.f;   // messengers, for any king, AI or player
    float decree_ai_reserve = 40.f;        // an AI king keeps this many messengers back for gifts and treaties
};

class Sim {
public:
    explicit Sim(World& w, Tuning t = {});

    void tick_day();             // advance one day; runs the monthly systems on day 0 of each month
    void tick_month();           // run every monthly system once
    void run_days(int days);

    // Hooks for events and players.
    void start_drought(float x, float y, float radius, float severity, int months);
    float aridity() const;       // era-wide harvest loss for the current year, 0..aridity_peak
    void raid_link(RealmId a, RealmId b, float damage);
    void set_player(RealmId r, bool is_player);  // a player realm keeps whatever tax, ration and relief it is given

    // Events. A player realm's events wait in World::pending until choose() (or the timeout).
    bool choose(int serial, int choice);         // false if no such pending event or choice
    bool fire_event(const std::string& id, RealmId r);  // fires now, ignoring conditions and chance (tests, modding)
    bool event_conditions_hold(const EventDef& e, RealmId r) const;
    std::string fill(const std::string& text, RealmId r, RealmId other = kNoRealm) const;  // {ruler} {realm} {other} {other_ruler}

    // Diplomacy. opinion(a, b): how a's king regards b.
    float opinion(RealmId a, RealmId b) const;
    void add_memory(RealmId holder, RealmId about, uint16_t kind, float value);
    void send_grain(RealmId from, RealmId to, float tonnes);  // aid if the receiver is hungry, else a gift
    void send_gift(RealmId from, RealmId to, float tonnes);   // copper; a proud king counts it
    bool propose_pact(RealmId from, RealmId to);              // the receiver accepts above pact_accept_at
    void break_pact(RealmId from, RealmId to);
    void set_pact(RealmId a, RealmId b, bool on);
    bool fire_letter(const std::string& id, RealmId r, RealmId other);  // r answers a letter from other

    // The king's points and decrees.
    bool spend(RealmId r, Pool pool, float cost);   // false (and nothing spent) if he hasn't enough
    float points_gain(RealmId r, Pool pool) const;  // per month
    bool can_enact(RealmId r, size_t decree, RealmId other = kNoRealm) const;
    bool enact(RealmId r, const std::string& key, RealmId other = kNoRealm);  // spends, applies, notes
    // Player diplomacy: as send_gift, send_grain and propose_pact, but paid for in messengers. False if short.
    bool court_gift(RealmId from, RealmId to, float tonnes);
    bool court_grain(RealmId from, RealmId to, float tonnes);
    bool court_pact(RealmId from, RealmId to);      // true if sworn; the messengers are spent either way
    static void roll_skills(Ruler& k, uint64_t hash);   // skills from a hash and his traits (no RNG draw)

    const World& world() const { return w_; }
    const Tuning& tuning() const { return t_; }

private:
    void succession_pass();
    void policy_pass();
    void climate_pass();
    void harvest_pass();
    void palace_pass();
    void trade_pass();
    void bronze_pass();
    void unrest_and_migration_pass();
    void culture_pass();
    void arrive(size_t p, CultureId c, float n);   // n people of culture c join province p (before they're added)
    void strain_pass();
    void event_pass();
    void diplomacy_pass();
    void points_pass();
    void decree_pass();
    float ai_weight(float base, const std::vector<std::pair<Trait, float>>& traits,
                    const std::vector<std::pair<EvCond, float>>& conds, RealmId r, RealmId other) const;
    void letter(const std::string& key, RealmId from, RealmId to, float amount);
    void fire(uint16_t def, RealmId r, RealmId other = kNoRealm);
    void resolve(uint16_t def, RealmId r, int choice, RealmId other);
    int ai_choice(const EventDef& e, RealmId r, RealmId other);
    void apply(const std::vector<EvEffect>& effects, RealmId r, RealmId other = kNoRealm);
    float event_var(EvVar v, RealmId r, RealmId other) const;
    bool condition_holds(const EvCond& c, RealmId r, RealmId other) const;
    float rand01() { return rand01(w_.rng_state); }
    static float rand01(uint64_t& state);
    void note(EventKind kind, RealmId r, std::string text);

    World& w_;
    Tuning t_;
    // Chronicle state for the AI policy notes: a realm is noted once when it crosses a threshold.
    std::vector<uint8_t> noted_cut_, noted_tax_;
    std::vector<int> last_aid_ask_;   // year each realm last asked for grain
};

// Reads a data file by name (e.g. "realms.csv") into `contents`; returns false if it does not exist.
// The game supplies one that reads through the engine (files packed into an export are not on disk).
using ReadFile = std::function<bool(const std::string& name, std::string& contents)>;

// Reads files from a folder on disk.
ReadFile read_from_dir(const std::string& dir);

// Loads a world from realms.csv, provinces.csv, adjacency.csv, trade_links.csv,
// and if present rulers.csv (realms without a row get an unnamed ruler) and events.csv + event_choices.csv.
// Returns an empty string on success, or an error message.
std::string load_world(const ReadFile& read, World& out);
std::string load_world(const std::string& dir, World& out);  // = load_world(read_from_dir(dir), out)

// Builds a synthetic world for performance tests: a grid of `n` provinces split among `realms` realms.
World make_synthetic_world(int n, int realms, uint64_t seed);

}  // namespace sharrum
