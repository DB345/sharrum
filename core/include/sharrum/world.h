// Sharrum simulation core — world state.
// Data-oriented layout: every province/realm field is its own flat array
// ("structure of arrays") so monthly passes over 2,000+ provinces stay cache-friendly.
#pragma once
#include <cstdint>
#include <array>
#include <string>
#include <vector>

namespace sharrum {

using ProvinceId = uint32_t;
using RealmId = uint16_t;
constexpr RealmId kNoRealm = 0xFFFF;
using CultureId = uint16_t;
constexpr CultureId kNoCulture = 0xFFFF;

// A people and its language. Languages of one family assimilate each other faster.
struct Culture {
    std::string key, name, family;
    uint32_t color = 0x888888;   // 0xRRGGBB for the Culture map mode
};

// Ruler personality traits (Personality Engine, first pass). Traits shift the policy targets in Sim::policy_pass.
enum class Trait : uint8_t { Ambitious, Cautious, Proud, Pious, Paranoid, Generous, Builder, Count, None = 0xFF };
constexpr const char* kTraitNames[] = {"ambitious", "cautious", "proud", "pious", "paranoid", "generous", "builder"};

// The king's three kinds of capacity, each a pool of points filled monthly by his skill and spent on decrees,
// gifts and treaties: the palace's scribes and their tablets, the messengers who carry letters between courts, and
// the chariots that guard the land.
enum class Pool : uint8_t { Tablets, Messengers, Chariots, Count };
constexpr const char* kPoolNames[] = {"tablets", "messengers", "chariots"};
constexpr int kPools = static_cast<int>(Pool::Count);
constexpr int kSkillMax = 5;

struct Ruler {
    std::string name;                     // empty when no name is attested: shown as "King of <realm>"
    int numeral = 1;                      // 1 = "I"; counts earlier holders of the same name in this realm
    int age = 30;
    int reign = 0;                        // years on the throne
    Trait traits[2] = {Trait::None, Trait::None};
    uint8_t skill[kPools] = {2, 2, 2};    // 0..kSkillMax: how fast each pool fills
    std::vector<std::string> name_pool;   // attested names heirs are drawn from
    std::vector<int> name_uses;           // per name_pool entry: how many rulers have borne it

    bool has(Trait t) const { return traits[0] == t || traits[1] == t; }
};

enum class Terrain : uint8_t { Plains, Hills, Mountains, Desert, River, Coastal, Marsh, Count };

// Base grain yield multiplier per terrain (tunable data, not logic).
constexpr float kTerrainYield[] = {1.00f, 0.75f, 0.35f, 0.15f, 1.40f, 0.85f, 0.60f};

struct Provinces {
    std::vector<uint32_t> id;           // external id from data files
    std::vector<std::string> name;
    std::vector<RealmId> owner;
    std::vector<Terrain> terrain;
    std::vector<float> x, y;            // map position (degrees lon/lat) for climate cells
    // population groups
    std::vector<float> farmers, palace_staff, artisans, displaced;
    // economy
    std::vector<float> grain_yield;     // base tonnes of grain per 1,000 farmers per month
    std::vector<float> grain_store;     // local stores (tonnes)
    std::vector<float> copper;          // copper output per month (tonnes)
    std::vector<uint8_t> has_palace, has_port;
    // state
    std::vector<float> unrest;          // 0..1
    std::vector<float> climate_mult;    // this month's yield multiplier from climate
    std::vector<float> land_cap;        // farmers the land supports at full yield; beyond it yields fall off
    std::vector<float> eat_need;        // this month's grain need (tonnes)
    std::vector<float> hunger;          // this month's unmet share of that need, 0..1
    // culture: the majority's, and one unassimilated minority (newcomers of another language)
    std::vector<CultureId> culture, minority_culture;
    std::vector<float> minority;        // 0..1, the minority's share of the people
    // adjacency in CSR form: neighbours of p are adj[adj_offset[p] .. adj_offset[p+1])
    std::vector<uint32_t> adj_offset, adj;

    size_t size() const { return id.size(); }
    void resize(size_t n);
};

struct Realms {
    std::vector<std::string> key, name;
    std::vector<ProvinceId> capital;
    std::vector<uint8_t> tin_source;    // realm sits on the eastern tin road
    std::vector<float> granary;         // palace granary (tonnes)
    std::vector<float> tin, copper, bronze;  // stocks (tonnes)
    std::vector<float> tax_rate;        // share of surplus grain taken by the palace, 0..1
    std::vector<float> ration;          // tonnes per 1,000 palace staff per month
    std::vector<float> relief;          // share of the granary the palace may send out as famine relief per month
    std::vector<uint8_t> player;        // 1 = a player sets this realm's policy; the AI leaves it alone
    std::vector<Ruler> ruler;
    std::vector<CultureId> culture;     // the court's
    // per-month diagnostics, rebuilt each tick
    std::vector<float> food_shortfall;  // 0..1
    std::vector<float> bronze_shortfall;// 0..1
    std::vector<float> ration_shortfall;// 0..1
    std::vector<float> trade_disruption;// 0..1
    std::vector<float> avg_unrest;      // 0..1
    std::vector<float> decline;         // 0..1, population lost since the realm's height
    std::vector<float> base_pop;        // farmers + artisans at the realm's height so far
    std::vector<float> strain;          // 0..100, the collapse meter
    std::vector<float> austerity;       // 0..1, how far palace rations sit below the full ration
    std::vector<float> food_raw;        // 0..1, food shortfall before famine relief
    std::vector<float> staff_need;      // tonnes a month to feed palace staff at the full ration
    std::vector<float> relief_given;    // tonnes of famine relief sent out this month
    // events
    std::vector<float> shock;           // 0..1, lasting blows from events (raids, burned palaces); fades each month
    std::vector<float> bronze_need_mult;// 1 = full bronze need; iron working lowers it
    std::vector<int> lean_months;       // months this year with a food shortfall before relief
    std::vector<int> lean_years;        // lean years in a row (4+ lean months)
    // the king's capacity (see Pool)
    std::vector<std::array<float, kPools>> points;
    std::vector<int> guard;             // months the chariots still guard the coast

    size_t size() const { return key.size(); }
    void resize(size_t n);
};

struct TradeLink {
    RealmId a, b;
    float capacity;     // tonnes of goods per month the link can carry at full health
    float health;       // 0..1, reduced by raids and wars, recovers slowly
};

struct DroughtCell {
    float x, y;         // centre (lon/lat)
    float radius;       // degrees
    float severity;     // 0..1 yield loss at the centre
    float dx, dy;       // drift per month
    int months_left;
};

// ---- Events: defined in events.csv and event_choices.csv, fired from simulation conditions ----
// A condition compares a realm value with a number ("food_raw>0.15"); an effect changes one ("granary*0.5").
enum class EvVar : uint8_t {
    FoodRaw, FoodShortfall, Unrest, Strain, GranaryMonths, Tin, BronzeShortfall, TradeDisruption, Decline,
    Austerity, LeanYears, RulerAge, Reign, Year, Aridity, Ports, TinSource, Shock, Minority,
    Opinion, TheirOpinion, Pact, Pacts, Tablets, Messengers, Chariots, Guard, Count
};
constexpr const char* kEvVarNames[] = {"food_raw", "food_shortfall", "unrest", "strain", "granary_months", "tin",
                                       "bronze_shortfall", "trade_disruption", "decline", "austerity", "lean_years",
                                       "ruler_age", "reign", "year", "aridity", "ports", "tin_source", "shock",
                                       "minority", "opinion", "their_opinion", "pact", "pacts", "tablets",
                                       "messengers", "chariots", "guard"};
// opinion: this realm's king's opinion of the other realm in a letter event; their_opinion: the other's of us;
// pact: 1 if the two are bound by treaty; pacts: how many treaties this realm has.
struct EvCond { EvVar var; char op; float value; };       // op: '<', '>', 'l' (<=), 'g' (>=), '='

enum class EvTarget : uint8_t {
    Granary, Tin, Copper, Bronze, Unrest, Farmers, Staff, Artisans, Links, Shock, Tax, BronzeNeed, Drought, Feed,
    Newcomers, SendGrain, Memory, Pact, Tablets, Messengers, Chariots, Guard, Minority, Count
};
constexpr const char* kEvTargetNames[] = {"granary", "tin", "copper", "bronze", "unrest", "farmers", "staff",
                                          "artisans", "links", "shock", "tax", "bronze_need", "drought", "feed",
                                          "newcomers", "send_grain", "memory", "pact", "tablets",
                                          "messengers", "chariots", "guard", "minority"};
// tablets/messengers/chariots-50: spend (or gain) the king's points. guard=24: the chariots guard the coast for that
// many months. minority*0.7: shrink the unassimilated minority across the realm.
// send_grain+share: that share of our granary goes to the other realm. memory:<kind>+value: the other realm's
// king remembers what we did. pact+1 swears a treaty with the other realm, pact-1 breaks it.
// op: '+' (a '-' is stored as + negative), '*', '='. "newcomers:sea_peoples+0.04" settles people of a culture.
struct EvEffect { EvTarget target; char op; float value; CultureId culture = kNoCulture; uint16_t memory = 0; };

struct EventChoice {
    std::string label;                  // the button: "Beg Egypt for grain"
    std::string result;                 // chronicle line; {ruler} and {realm} are filled in
    std::vector<EvEffect> effects;
    float ai_base = 1.f;                // AI weight: base plus a modifier per trait the ruler has
    std::vector<std::pair<Trait, float>> ai_traits;
    std::vector<std::pair<EvCond, float>> ai_conds;   // "granary_months<12?-0.8": added while the condition holds
};

struct EventDef {
    std::string id, title, text;        // text may use {ruler} and {realm}
    std::vector<RealmId> realms;        // empty = any realm
    std::vector<EvCond> conds;          // all must hold
    float chance = 0.f;                 // per month while the conditions hold
    int cooldown_years = 0;             // before it can fire again in the same realm
    bool once = false;                  // at most once per realm per game
    bool letter = false;                // fired by diplomacy with another realm (chance 0); text may use {other}, {other_ruler}
    std::vector<EvEffect> effects;      // applied when it fires, before the choice
    std::vector<EventChoice> choices;
};

// A decree: something a king can do whenever he has the points (decrees.csv).
struct DecreeDef {
    std::string key, name, text, desc;  // text: chronicle line ({ruler} {realm} {other} {other_ruler} {other_king})
    Pool pool = Pool::Tablets;
    float cost = 0.f;
    bool needs_other = false;           // aimed at another realm (an envoy), which conditions may test as `opinion`
    std::vector<EvCond> conds;
    std::vector<EvEffect> effects;
    float ai_base = 0.f;                // the AI enacts the best decree whose weight reaches 1
    std::vector<std::pair<Trait, float>> ai_traits;
    std::vector<std::pair<EvCond, float>> ai_conds;
};

// An event waiting for a player's choice.
struct PendingEvent {
    int serial;
    uint16_t def;
    RealmId realm;
    RealmId other = kNoRealm;           // the realm that wrote, for letters
    int months_waiting = 0;
};

// Notable things the simulation did, for the chronicle. The game drains World::events.
enum class EventKind : uint8_t { RulerDied, RationsCut, RationsRestored, TaxLightened, Event, CultureShift, Letter, Decree };

// ---- Diplomacy: kings remember favours and insults ----
struct MemoryKind {
    std::string key, name;              // "grain_aid", "sent grain in a famine"
    float decay = 0.1f;                 // share lost per year
    float inherit = 0.5f;               // share an heir keeps when the king who holds it dies
};
struct Memory {
    RealmId holder, about;              // the king of `holder` remembers what `about` did
    uint16_t kind;
    float value;                        // opinion points, + or -
};
struct SimEvent {
    int year, day;
    EventKind kind;
    RealmId realm;
    std::string text;   // ready-to-show chronicle line
    RealmId other = kNoRealm;   // for letters: the realm written to
};

struct Calendar {
    int year = -1350;   // negative = BCE
    int day = 0;        // 0..359 (schematic 12 x 30 day calendar)
    int month() const { return day / 30; }
};

struct World {
    Provinces prov;
    Realms realm;
    std::vector<TradeLink> links;
    std::vector<Culture> cultures;
    std::vector<MemoryKind> memory_kinds;
    std::vector<Memory> memories;
    std::vector<float> relation_base;    // [a * realms + b]: a's standing view of b (relations.csv), opinion points
    std::vector<uint8_t> pact;           // [a * realms + b], symmetric: bound by a treaty of brotherhood
    std::vector<std::pair<std::string, std::string>> letters;  // chronicle templates by key (letters.csv)
    std::vector<DroughtCell> droughts;
    Calendar cal;
    // Deterministic: same seed = same history. Three streams, so the weather and the kings' lives do not
    // shift when a policy or a choice changes how often the other systems roll.
    uint64_t rng_state = 0x5A2E1350ULL;  // climate and succession (the seed)
    uint64_t rng_people = 0;             // migration; derived from the seed when 0
    uint64_t rng_events = 0;             // events; derived from the seed when 0
    std::vector<SimEvent> events;        // appended by the sim; the game reads and clears it
    std::vector<EventDef> event_defs;    // loaded from events.csv (optional)
    std::vector<DecreeDef> decrees;      // loaded from decrees.csv (optional)
    std::vector<PendingEvent> pending;   // events waiting for a player's choice
    std::vector<int> event_last_year;    // [def * realms + realm]: year it last fired there, or kNever
    int next_event_serial = 1;
    static constexpr int kNever = -1000000;

    void build_adjacency(const std::vector<std::pair<uint32_t, uint32_t>>& edges);
    int province_index(uint32_t external_id) const;
    int realm_index(const std::string& key) const;
    int culture_index(const std::string& key) const;
    int memory_kind_index(const std::string& key) const;
    bool has_pact(RealmId a, RealmId b) const { return pact.size() > size_t(a) * realm.size() + b && pact[a * realm.size() + b]; }
    // 0 same culture, 0.5 same language family, 1 unrelated (or unknown)
    float culture_distance(CultureId a, CultureId b) const;
    std::string ruler_title(RealmId r) const;   // "Suppiluliuma I", or "the King of Isuwa" when unnamed
    std::string king_of(RealmId r) const;
    int decree_index(const std::string& key) const;       // "Suppiluliuma I of Hatti", or "the King of Isuwa"
};

}  // namespace sharrum
