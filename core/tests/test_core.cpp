// Core tests: run with `ctest` or
//   ./sharrum_tests <game/data dir> <tests/fixtures/provinces.rle>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <fstream>
#include <string>
#include <vector>

#include "sharrum/map_index.h"
#include "sharrum/sim.h"

using namespace sharrum;

static int failures = 0;
#define CHECK(cond, msg)                                              \
    do {                                                              \
        if (!(cond)) { std::printf("FAIL: %s\n", msg); ++failures; }  \
        else std::printf("ok:   %s\n", msg);                          \
    } while (0)

static World load(const std::string& dir) {
    World w;
    std::string err = load_world(dir, w);
    if (!err.empty()) { std::printf("load error: %s\n", err.c_str()); std::exit(2); }
    return w;
}

static bool all_finite(const World& w) {
    for (size_t p = 0; p < w.prov.size(); ++p)
        if (!std::isfinite(w.prov.farmers[p]) || !std::isfinite(w.prov.grain_store[p]) || w.prov.farmers[p] < 0)
            return false;
    for (size_t r = 0; r < w.realm.size(); ++r)
        if (!std::isfinite(w.realm.strain[r]) || w.realm.strain[r] < 0 || w.realm.strain[r] > 100) return false;
    return true;
}

static int province_named(const World& w, const std::string& name) {
    for (size_t p = 0; p < w.prov.size(); ++p)
        if (w.prov.name[p] == name) return static_cast<int>(p);
    return -1;
}

// The fixture is provinces.png run-length encoded: width, height, then (run, r, g, b) records.
static bool read_rle(const std::string& path, int& width, int& height, std::vector<uint8_t>& rgb) {
    std::ifstream f(path, std::ios::binary);
    if (!f) return false;
    uint32_t w = 0, h = 0;
    f.read(reinterpret_cast<char*>(&w), 4);
    f.read(reinterpret_cast<char*>(&h), 4);
    width = static_cast<int>(w); height = static_cast<int>(h);
    rgb.clear();
    rgb.reserve(size_t(w) * h * 3);
    uint32_t run; uint8_t c[3];
    while (f.read(reinterpret_cast<char*>(&run), 4) && f.read(reinterpret_cast<char*>(c), 3))
        for (uint32_t i = 0; i < run; ++i) rgb.insert(rgb.end(), c, c + 3);
    return rgb.size() == size_t(w) * h * 3;
}

// Population (farmers + artisans) of every realm, summed.
static float realm_people(const World& w) {
    float a = 0.f;
    for (size_t p = 0; p < w.prov.size(); ++p)
        if (w.prov.owner[p] != kNoRealm) a += w.prov.farmers[p] + w.prov.artisans[p];
    return a;
}

// low_share: all realms' people at their lowest. worst/best_realm: the lowest low point of any one realm, and
// the highest.
struct EraResult { float low_share = 1e30f, hatti_low = 1e30f, peak_strain = 0.f, worst_realm = 1e30f, best_realm = 0.f; int falls = 0; float bronze_short = 0.f; };

// Runs 1350-900 BCE with random weather. ai=false is the do-nothing run: every realm keeps its starting policy.
// Shares are measured against 1250 BCE, the eve of the dry period (the golden age grows the realms ~40%).
static EraResult run_era(const std::string& dir, uint64_t seed, bool ai) {
    World w = load(dir);
    w.rng_state = seed;
    Tuning t;
    t.event_timeout_months = 1;   // do-nothing realms still face every event; their answers are trait rolls
    Sim s(w, t);
    if (!ai) for (size_t r = 0; r < w.realm.size(); ++r) s.set_player(static_cast<RealmId>(r), true);
    const int hatti = w.realm_index("hatti");
    const size_t n = w.realm.size();
    std::vector<float> at_1250(n, 0.f), low(n, 1e30f);
    float total_1250 = 0.f;
    EraResult e;
    while (w.cal.year < -900) {
        s.run_days(360);
        std::vector<float> pop(n, 0.f);
        for (size_t p = 0; p < w.prov.size(); ++p)
            if (w.prov.owner[p] != kNoRealm) pop[w.prov.owner[p]] += w.prov.farmers[p] + w.prov.artisans[p];
        float total = 0.f;
        for (float v : pop) total += v;
        if (w.cal.year == -1250) { at_1250 = pop; total_1250 = total; }
        if (w.cal.year <= -1250) continue;
        e.low_share = std::min(e.low_share, total / total_1250);
        for (size_t r = 0; r < n; ++r) low[r] = std::min(low[r], pop[r] / at_1250[r]);
        for (float v : w.realm.strain) e.peak_strain = std::max(e.peak_strain, v);
        for (float v : w.realm.bronze_shortfall) e.bronze_short = std::max(e.bronze_short, v);
        for (auto& ev : w.events) e.falls += ev.text.rfind("The Palace Falls", 0) == 0;
        w.events.clear();
    }
    e.hatti_low = low[hatti];
    for (float v : low) { e.worst_realm = std::min(e.worst_realm, v); e.best_realm = std::max(e.best_realm, v); }
    return e;
}

int main(int argc, char** argv) {
    const std::string dir = argc > 1 ? argv[1] : "../game/data";

    {   // Loading the map draft 2 slice
        World w = load(dir);
        CHECK(w.prov.size() == 260, "loads 260 land provinces");
        CHECK(w.realm.size() == 8, "loads 8 realms");
        CHECK(w.links.size() == 12, "loads 12 trade links");
        int hatti = w.realm_index("hatti");
        CHECK(hatti >= 0 && w.prov.name[w.realm.capital[hatti]] == "Hattusa", "Hatti's capital is Hattusa");
        bool every_province_has_neighbours = true;
        for (size_t p = 0; p < w.prov.size(); ++p)
            if (w.prov.adj_offset[p + 1] == w.prov.adj_offset[p] && w.prov.has_port[p] == 0)
                every_province_has_neighbours = false;
        CHECK(every_province_has_neighbours, "every inland province has a land neighbour");
    }

    Tuning calm;                       // no random droughts, so tests compare like with like
    calm.drought_chance_per_month = 0.f;

    World base = load(dir);
    Sim sb(base, calm);
    sb.run_days(360 * 2);
    int hatti = base.realm_index("hatti");
    CHECK(all_finite(base), "two calm years: all values finite and in range");
    float worst = 0.f;
    for (size_t r = 0; r < base.realm.size(); ++r) worst = std::max(worst, base.realm.strain[r]);
    std::printf("      calm years: highest Strain of any realm %.1f\n", worst);
    CHECK(worst < 25.f, "calm years: every realm's Strain stays low");
    CHECK(base.realm.bronze_shortfall[hatti] < 0.1f, "calm years: Hatti's smiths get enough bronze");
    CHECK(base.cal.year == -1348, "calendar advanced two years (1350 -> 1348 BCE)");

    {   // A severe three-year drought: Hatti's palaces absorb it with famine relief, at the cost of their granary.
        World w = load(dir);
        Sim s(w, calm);
        s.start_drought(34.5f, 39.2f, 4.0f, 0.8f, 36);
        s.run_days(360 * 2);
        std::printf("      Hatti: Strain calm %.1f vs drought %.1f; granary calm %.0f t vs drought %.0f t\n",
                    base.realm.strain[hatti], w.realm.strain[hatti], base.realm.granary[hatti], w.realm.granary[hatti]);
        CHECK(w.realm.strain[hatti] > base.realm.strain[hatti] + 2.f, "drought raises Hatti's Strain");
        CHECK(w.realm.granary[hatti] < base.realm.granary[hatti] * 0.8f, "famine relief drains Hatti's granary");
        CHECK(all_finite(w), "drought run: all values finite and in range");
    }

    {   // The whole era with random weather: golden age, collapse during the dry period, recovery after it.
        World w = load(dir);
        Sim s(w);
        auto avg = [&] { float a = 0; for (float v : w.realm.strain) a += v; return a / w.realm.size(); };
        auto people = [&] { return realm_people(w); };
        float strain_1300 = 0, pop_1250 = 0, peak = 0, pop_low = 1e30f, strain_900 = 0, golden_bronze = 0;
        while (w.cal.year < -900) {
            s.run_days(360);
            int y = -w.cal.year;
            if (y > 1250) for (float v : w.realm.bronze_shortfall) golden_bronze = std::max(golden_bronze, v);
            if (y == 1300) strain_1300 = avg();
            if (y == 1250) pop_1250 = people();
            if (y <= 1190 && y >= 1080) { for (float v : w.realm.strain) peak = std::max(peak, v); pop_low = std::min(pop_low, people()); }
        }
        strain_900 = avg();
        std::printf("      avg Strain 1300 BCE %.1f; worst Strain 1190-1080 %.1f; people at low %.0f%% of 1250; avg Strain 900 BCE %.1f\n",
                    strain_1300, peak, 100.f * pop_low / pop_1250, strain_900);
        CHECK(strain_1300 < 10.f, "golden age: average Strain stays low in 1300 BCE");
        CHECK(golden_bronze == 0.f, "golden age: every realm's smiths get their bronze until 1250 BCE");
        CHECK(peak > 30.f, "collapse: some realm's Strain passes 30 during the dry period");
        CHECK(pop_low < 0.8f * pop_1250, "collapse: population falls by over a fifth");
        CHECK(pop_low > 0.3f * pop_1250, "collapse is not total: over 30% of the people survive the low point");
        CHECK(strain_900 < 15.f, "recovery: average Strain falls again by 900 BCE");
        CHECK(all_finite(w), "450-year run: all values finite and in range");
    }

    {   // Cutting every route out of Mitanni (the tin road) should starve Hatti's smiths.
        World w = load(dir);
        Sim s(w, calm);
        RealmId mitanni = static_cast<RealmId>(w.realm_index("mitanni"));
        for (int m = 0; m < 48; ++m) {
            for (const char* k : {"hatti", "alashiya", "isuwa"})
                s.raid_link(static_cast<RealmId>(w.realm_index(k)), mitanni, 1.0f);
            s.run_days(30);
        }
        std::printf("      Hatti bronze shortfall: calm %.2f vs tin cut %.2f\n",
                    base.realm.bronze_shortfall[hatti], w.realm.bronze_shortfall[hatti]);
        CHECK(w.realm.trade_disruption[hatti] > 0.15f, "raids show up as trade disruption");
        CHECK(w.realm.bronze_shortfall[hatti] > base.realm.bronze_shortfall[hatti], "cut tin road causes bronze shortfall");
    }

    {   // Determinism: same seed, same history.
        World a = load(dir), b = load(dir);
        Sim sa(a), sb2(b);
        sa.run_days(360 * 5);
        sb2.run_days(360 * 5);
        bool same = true;
        for (size_t r = 0; r < a.realm.size(); ++r) same &= a.realm.strain[r] == b.realm.strain[r];
        CHECK(same, "same seed gives identical five-year history");
    }

    {   // Rulers load from rulers.csv; unnamed kings show as "King of <realm>".
        World w = load(dir);
        int hatti = w.realm_index("hatti"), isuwa = w.realm_index("isuwa");
        const Ruler& k = w.realm.ruler[hatti];
        CHECK(w.ruler_title(hatti) == "Suppiluliuma I" && k.age == 32 && k.has(Trait::Ambitious) &&
                  k.has(Trait::Cautious) && k.name_pool.size() == 6,
              "Hatti starts under Suppiluliuma I, 32, ambitious and cautious, with six names in the pool");
        CHECK(w.ruler_title(isuwa) == "the King of Isuwa" && w.realm.ruler[isuwa].name_pool.empty() &&
                  w.realm.ruler[isuwa].has(Trait::Paranoid),
              "Isuwa's king is unnamed, paranoid, with no name pool");
    }

    {   // Succession: the same seed crowns the same heirs, and every heir is valid.
        World a = load(dir), b = load(dir);
        Sim sa(a), sb2(b);
        sa.run_days(360 * 450);
        sb2.run_days(360 * 450);
        std::vector<std::string> ea, eb;
        for (auto& e : a.events) if (e.kind == EventKind::RulerDied) ea.push_back(e.text);
        for (auto& e : b.events) if (e.kind == EventKind::RulerDied) eb.push_back(e.text);
        std::printf("      %zu successions in 450 years; first: %s\n", ea.size(), ea.empty() ? "-" : ea[0].c_str());
        CHECK(ea.size() > 40 && ea == eb, "succession is deterministic: same seed, same 450 years of kings");
        bool valid = true;
        for (size_t r = 0; r < a.realm.size(); ++r) {
            const Ruler& k = a.realm.ruler[r];
            valid &= k.traits[0] != k.traits[1] && k.traits[0] != Trait::None && k.traits[1] != Trait::None;
            valid &= k.age >= 18 && k.age < 18 + 17 + 451;
            if (k.name_pool.empty()) { valid &= k.name.empty(); continue; }
            int idx = -1;
            for (size_t i = 0; i < k.name_pool.size(); ++i) if (k.name_pool[i] == k.name) idx = static_cast<int>(i);
            valid &= idx >= 0 && k.numeral == k.name_uses[idx];
        }
        CHECK(valid, "heirs have two different traits, names from their pool and the right numeral");
        bool heir_ages = true;
        World c = load(dir);
        Sim sc(c);
        for (int y = 0; y < 450; ++y) {
            size_t before = c.events.size();
            sc.run_days(360);
            for (size_t i = before; i < c.events.size(); ++i)
                if (c.events[i].kind == EventKind::RulerDied) {
                    int age = c.realm.ruler[c.events[i].realm].age;   // aged at most once since accession
                    heir_ages &= age >= 18 && age <= 35;
                }
        }
        CHECK(heir_ages, "heirs take the throne aged 18 to 34");
    }

    {   // A player realm is never touched by the AI; the AI does move the others.
        World w = load(dir);
        w.event_defs.clear();   // events may change a player's taxes; this checks the AI alone
        Sim s(w);
        RealmId hatti = static_cast<RealmId>(w.realm_index("hatti"));
        s.set_player(hatti, true);
        w.realm.tax_rate[hatti] = 0.27f; w.realm.ration[hatti] = 13.f; w.realm.relief[hatti] = 0.05f;
        bool untouched = true, others_moved = false;
        while (w.cal.year < -900) {
            s.run_days(360);
            untouched &= w.realm.tax_rate[hatti] == 0.27f && w.realm.ration[hatti] == 13.f &&
                         w.realm.relief[hatti] == 0.05f;
            for (size_t r = 0; r < w.realm.size(); ++r)
                if (r != hatti && (w.realm.tax_rate[r] != 0.2f || w.realm.ration[r] != 18.f)) others_moved = true;
        }
        bool no_notes = true;
        for (auto& e : w.events) no_notes &= e.realm != hatti || e.kind == EventKind::RulerDied || e.kind == EventKind::CultureShift;
        CHECK(untouched && no_notes, "a player realm keeps its tax, rations and relief for 450 years");
        CHECK(others_moved, "the AI changes the policy of the other realms");
    }

    {   // Austerity: cut rations save grain but drive palace staff away and count toward unrest and Strain.
        World full = load(dir), cut = load(dir);
        Sim sf(full, calm), sc(cut, calm);
        RealmId hatti = static_cast<RealmId>(full.realm_index("hatti"));
        for (Sim* s : {&sf, &sc}) for (size_t r = 0; r < full.realm.size(); ++r) s->set_player(static_cast<RealmId>(r), true);
        cut.realm.ration[hatti] = 9.f;
        sf.run_days(360 * 2);
        sc.run_days(360 * 2);
        auto staff = [&](const World& w) { float a = 0; for (size_t p = 0; p < w.prov.size(); ++p) if (w.prov.owner[p] == hatti) a += w.prov.palace_staff[p]; return a; };
        std::printf("      Hatti at half rations: austerity %.2f, staff %.0f vs %.0f, Strain %.1f vs %.1f, granary %.0f vs %.0f t\n",
                    cut.realm.austerity[hatti], staff(cut), staff(full), cut.realm.strain[hatti], full.realm.strain[hatti],
                    cut.realm.granary[hatti], full.realm.granary[hatti]);
        CHECK(std::fabs(cut.realm.austerity[hatti] - 0.5f) < 1e-4f && full.realm.austerity[hatti] == 0.f,
              "half rations count as 0.5 austerity");
        CHECK(staff(cut) < staff(full) * 0.9f, "austerity drives palace staff away");
        CHECK(cut.realm.strain[hatti] > full.realm.strain[hatti] + 2.f, "austerity raises Strain");
        CHECK(cut.realm.granary[hatti] > full.realm.granary[hatti], "austerity saves grain");

        // In calm years unrest decays faster than austerity adds it; under a drought it adds to hunger's unrest.
        World dfull = load(dir), dcut = load(dir);
        Sim df(dfull, calm), dc(dcut, calm);
        for (Sim* s : {&df, &dc}) {
            for (size_t r = 0; r < dfull.realm.size(); ++r) s->set_player(static_cast<RealmId>(r), true);
            s->start_drought(34.5f, 39.2f, 4.0f, 0.8f, 36);
        }
        dcut.realm.ration[hatti] = 9.f;
        df.run_days(360 * 2);
        dc.run_days(360 * 2);
        CHECK(dcut.realm.avg_unrest[hatti] > dfull.realm.avg_unrest[hatti], "under a drought, austerity adds to unrest");
    }

    {   // With AI rulers the realms come through the collapse better than the do-nothing run, on five weather seeds.
        const uint64_t seeds[] = {0x5A2E1350ULL, 1, 2, 3, 4};
        float ai_sum = 0.f, off_sum = 0.f, ai_hatti = 0.f, off_hatti = 0.f;
        int ai_better = 0, ai_falls = 0, off_falls = 0;
        bool bronze_bites = true;
        bool ai_band = true, ai_varied = true;
        for (uint64_t seed : seeds) {
            EraResult ai = run_era(dir, seed, true), off = run_era(dir, seed, false);
            std::printf("      seed %llx: people at low %.0f%% with AI vs %.0f%% do-nothing; realms %.0f-%.0f%%; Hatti low %.0f%% vs %.0f%%; peak Strain %.1f vs %.1f; palaces fall %d vs %d\n",
                        static_cast<unsigned long long>(seed), 100 * ai.low_share, 100 * off.low_share,
                        100 * ai.worst_realm, 100 * ai.best_realm,
                        100 * ai.hatti_low, 100 * off.hatti_low, ai.peak_strain, off.peak_strain, ai.falls, off.falls);
            ai_falls += ai.falls; off_falls += off.falls;
            bronze_bites &= ai.bronze_short > 0.3f;
            ai_sum += ai.low_share; off_sum += off.low_share;
            ai_hatti += ai.hatti_low; off_hatti += off.hatti_low;
            ai_better += ai.low_share > off.low_share;
            ai_band &= ai.low_share > 0.3f && ai.low_share < 0.85f;
            ai_varied &= ai.worst_realm < 0.40f && ai.best_realm > 0.55f;
        }
        CHECK(ai_sum > off_sum && ai_better >= 3, "AI realms lose fewer people than the do-nothing run (on average, and on 3 of 5 seeds or more)");
        CHECK(ai_falls < off_falls, "AI rulers lose fewer palaces than the do-nothing run");
        // Balance pass 3 targets: the Sea Peoples can break palaces, but not every one, and not on every seed.
        // Falls are rare events, so count them over 20 seeds (AI only; an era takes ~0.1 s).
        int fall_seeds = 0, falls20 = 0;
        for (uint64_t seed = 0; seed < 20; ++seed) {
            const int f = run_era(dir, seed == 0 ? 0x5A2E1350ULL : seed, true).falls;
            falls20 += f; fall_seeds += f > 0;
        }
        std::printf("      20 seeds with AI: palaces fall on %d, %d in all\n", fall_seeds, falls20);
        CHECK(fall_seeds >= 3 && fall_seeds <= 12 && falls20 <= 2 * 20,
              "with AI, palaces fall on 3-12 of 20 seeds, at most 2 a seed on average");
        CHECK(bronze_bites, "on every seed the raids leave some realm short of bronze");
        CHECK(ai_hatti > off_hatti, "Hatti's AI keeps more people at the low point than doing nothing");
        // Balance pass 2 targets: a severe but partial collapse that differs from realm to realm.
        CHECK(ai_band, "with AI, the realms keep 30-85% of their people at the low point on every seed");
        CHECK(ai_varied, "on every seed some realm falls below 40% of its people while another keeps over 55%");
    }

    {   // Events: loaded from data, fired from conditions, decided by the AI or waiting for the player.
        World w = load(dir);
        CHECK(w.event_defs.size() == 16, "loads 16 events, 2 of them letters");
        bool choices_ok = true;
        for (auto& e : w.event_defs) choices_ok &= (e.choices.empty() && !e.letter) || e.choices.size() >= 2;
        CHECK(choices_ok, "every event offers no choice or at least two");

        Sim s(w);
        RealmId hatti = static_cast<RealmId>(w.realm_index("hatti"));
        s.set_player(hatti, true);
        const float g0 = w.realm.granary[hatti];
        CHECK(s.fire_event("grain_ships", hatti) && w.pending.size() == 1, "a player realm's event waits for a choice");
        const int serial = w.pending[0].serial;
        CHECK(!s.choose(serial, 5), "an out-of-range choice is refused");
        CHECK(s.choose(serial, 0) && w.pending.empty(), "choosing resolves the event");
        CHECK(w.realm.granary[hatti] == g0 + 1500.f && w.realm.shock[hatti] > 0.f, "'Beg Egypt for grain' adds grain and shock");
        CHECK(!w.events.empty() && w.events.back().kind == EventKind::Event &&
                  w.events.back().text.rfind("Grain Ships for Hatti. Suppiluliuma I asks Pharaoh", 0) == 0,
              "the choice is written to the chronicle with the ruler's name");

        s.fire_event("rains_fail", hatti);
        s.run_days(30 * s.tuning().event_timeout_months + 1);
        CHECK(w.pending.empty(), "an unanswered event is decided after the timeout");

        RealmId seha = static_cast<RealmId>(w.realm_index("seha"));
        const size_t before = w.events.size();
        CHECK(s.fire_event("ships_coming", seha) && w.pending.empty() && w.events.size() == before + 1,
              "an AI realm decides at once");
        CHECK(w.realm.shock[seha] > 0.f, "a raid leaves a shock");
    }

    {   // Over the era: same seed, same events; once-only events fire at most once; raids come in the dry period.
        auto chronicle = [&](uint64_t seed) {
            World w = load(dir);
            w.rng_state = seed;
            Sim s(w);
            std::vector<std::string> lines;
            std::vector<int> years;
            while (w.cal.year < -900) {
                s.run_days(360);
                for (auto& e : w.events)
                    if (e.kind == EventKind::Event) { lines.push_back(e.text); years.push_back(e.year); }
                w.events.clear();
            }
            return std::make_pair(lines, years);
        };
        auto a = chronicle(7), b = chronicle(7);
        CHECK(a.first == b.first && !a.first.empty(), "same seed, same events");
        int raids = 0, pylos = 0;
        bool raid_years = true;
        for (size_t i = 0; i < a.first.size(); ++i) {
            if (a.first[i].rfind("The Ships Are Coming", 0) == 0) {
                ++raids;
                raid_years &= a.second[i] >= -1210 && a.second[i] <= -1150;
            }
            pylos += a.first[i].rfind("Pylos Burns", 0) == 0;
        }
        std::printf("      seed 7: %zu events, %d raids\n", a.first.size(), raids);
        CHECK(raids >= 5 && raid_years, "raids from the sea come between 1210 and 1150 BCE");
        CHECK(pylos <= 1, "a once-only event fires at most once");
    }

    {   // Diplomacy: kings remember favours and insults, swear brotherhood and break oaths.
        World w = load(dir);
        Sim s(w);
        const RealmId hatti = static_cast<RealmId>(w.realm_index("hatti"));
        const RealmId mitanni = static_cast<RealmId>(w.realm_index("mitanni"));
        const RealmId ahh = static_cast<RealmId>(w.realm_index("ahhiyawa"));
        CHECK(w.memory_kinds.size() == 7 && !w.letters.empty(), "loads 7 kinds of memory and the letter lines");
        auto& R = w.realm;
        for (auto r : {hatti, mitanni, ahh}) R.ruler[r].traits[0] = R.ruler[r].traits[1] = Trait::None;
        const float o0 = s.opinion(mitanni, hatti);
        R.copper[hatti] = 100.f;
        s.send_gift(hatti, mitanni, 10.f);
        CHECK(R.copper[hatti] == 90.f && s.opinion(mitanni, hatti) > o0, "a greeting gift moves copper and is remembered");
        R.ruler[ahh].traits[0] = Trait::Proud;
        const float a0 = s.opinion(ahh, hatti);
        s.send_gift(hatti, ahh, 1.f);
        CHECK(s.opinion(ahh, hatti) < a0, "a proud king counts a small gift as an insult");
        bool named = false, doubled = false;
        for (auto& e : w.events) {
            named |= e.kind == EventKind::Letter && e.other == mitanni;
            doubled |= e.text.find("of Ahhiyawa of Ahhiyawa") != std::string::npos ||
                       e.text.find("of Mitanni of Mitanni") != std::string::npos;
        }
        CHECK(named && !doubled, "letters are noted for both realms and name an unnamed king once");

        const size_t before = w.memories.size();
        s.add_memory(mitanni, hatti, static_cast<uint16_t>(w.memory_kind_index("gift")), 5.f);
        CHECK(w.memories.size() == before, "a second memory of the same kind adds to the first");

        s.set_pact(hatti, mitanni, true);
        CHECK(w.has_pact(mitanni, hatti), "a treaty binds both realms");
        const float bound = s.opinion(mitanni, hatti);
        s.break_pact(hatti, mitanni);
        CHECK(!w.has_pact(mitanni, hatti) && s.opinion(mitanni, hatti) < bound - 30.f, "a broken oath is a deep grudge");

        // Memories fade by the year; an heir keeps only part of his father's.
        float grudge = 0.f;
        for (auto& m : w.memories) if (m.holder == mitanni && m.about == hatti && w.memory_kinds[m.kind].key == "oath_broken") grudge = m.value;
        World w2 = w;
        Sim s2(w2);
        w2.event_defs.clear();
        s2.run_days(30 * 360);
        float later = 0.f, gift_left = 0.f;
        for (auto& m : w2.memories) {
            if (m.holder == mitanni && m.about == hatti && w2.memory_kinds[m.kind].key == "oath_broken") later = m.value;
            if (m.holder == mitanni && m.about == hatti && w2.memory_kinds[m.kind].key == "gift") gift_left = m.value;
        }
        CHECK(later < 0.f && later > grudge && gift_left == 0.f,
              "over 30 years a gift is forgotten, a broken oath only fades");
    }

    {   // A hungry realm writes for grain; a player king gets the letter to answer.
        World w = load(dir);
        Sim s(w);
        const RealmId hatti = static_cast<RealmId>(w.realm_index("hatti"));
        const RealmId mitanni = static_cast<RealmId>(w.realm_index("mitanni"));
        s.set_player(hatti, true);
        CHECK(s.fire_letter("aid_request", hatti, mitanni) && w.pending.size() == 1 && w.pending[0].other == mitanni,
              "a letter to a player waits for an answer and knows who wrote");
        w.realm.granary[hatti] = 1000.f;
        const float g0 = w.realm.granary[hatti], m0 = w.realm.granary[mitanni];
        const float o0 = s.opinion(mitanni, hatti);
        CHECK(s.choose(w.pending[0].serial, 0) && w.realm.granary[hatti] < g0 && w.realm.granary[mitanni] > m0 &&
              s.opinion(mitanni, hatti) > o0, "sending grain moves it and earns gratitude");
        CHECK(s.fire_letter("pact_offer", hatti, mitanni) && s.choose(w.pending.back().serial, 0) &&
              w.has_pact(hatti, mitanni), "a player can swear brotherhood when offered");
    }

    {   // Over the era the AI makes friends and enemies.
        World w = load(dir);
        Sim s(w);
        int gifts = 0, aid = 0, pacts_sworn = 0;
        for (int y = 0; y < 450; ++y) {
            s.run_days(360);
            for (auto& e : w.events) {
                if (e.kind != EventKind::Letter) continue;
                gifts += e.text.find("greeting gift") != std::string::npos;
                aid += e.text.find("grain to") != std::string::npos;
                pacts_sworn += e.text.find("swear brotherhood") != std::string::npos;
            }
            w.events.clear();
        }
        std::printf("      diplomacy: %d gifts, %d famine shipments, %d treaties\n", gifts, aid, pacts_sworn);
        CHECK(gifts > 50 && gifts < 600 && aid > 0 && aid < 80 && pacts_sworn >= 1, "kings exchange gifts, some famine grain, and treaties");
    }

    {   // The king's points: tablets, messengers and chariots, spent on decrees.
        World w = load(dir);
        const RealmId hatti = static_cast<RealmId>(w.realm_index("hatti"));
        const RealmId mitanni = static_cast<RealmId>(w.realm_index("mitanni"));
        CHECK(w.decrees.size() >= 6 && w.realm.ruler[hatti].skill[2] == 5 && w.realm.ruler[mitanni].skill[1] == 4,
              "loads the decrees, and attested kings' skills from rulers.csv");
        bool in_range = true, varied = false;
        for (auto& k : w.realm.ruler)
            for (int i = 0; i < kPools; ++i) { in_range &= k.skill[i] <= kSkillMax; varied |= k.skill[i] != k.skill[0]; }
        CHECK(in_range && varied, "unattested kings get skills from 0 to 5 that differ");
        Tuning t;
        Sim s(w, t);
        s.set_player(hatti, true);
        w.event_defs.clear();
        const float before = w.realm.points[hatti][2];
        s.tick_month();
        CHECK(std::fabs(w.realm.points[hatti][2] - before - (t.points_base + 5.f)) < 1e-3f, "a pool gains its base plus the king's skill each month");
        w.realm.points[hatti] = {t.points_cap, t.points_cap, t.points_cap};
        s.tick_month();
        CHECK(w.realm.points[hatti][0] == t.points_cap, "points stop at the cap");

        auto& P = w.prov;
        float unrest0 = 0.f;
        for (size_t p = 0; p < P.size(); ++p) if (P.owner[p] == hatti) { P.unrest[p] = 0.4f; unrest0 += 0.4f; }
        w.realm.points[hatti][0] = 10.f;
        s.tick_month();   // the realm values the conditions read are rebuilt each month
        for (size_t p = 0; p < P.size(); ++p) if (P.owner[p] == hatti) P.unrest[p] = 0.4f;
        w.realm.points[hatti][0] = 10.f;
        CHECK(!s.enact(hatti, "release_debts"), "a decree needs the points");
        w.realm.points[hatti][0] = 200.f;
        w.events.clear();
        const float cost = w.decrees[static_cast<size_t>(w.decree_index("release_debts"))].cost;
        CHECK(s.enact(hatti, "release_debts") && w.realm.points[hatti][0] == 200.f - cost && !w.events.empty() &&
              w.events.back().kind == EventKind::Decree, "a decree spends its points and is noted in the chronicle");
        float unrest1 = 0.f;
        for (size_t p = 0; p < P.size(); ++p) if (P.owner[p] == hatti) unrest1 += P.unrest[p];
        CHECK(unrest1 < unrest0 * 0.7f, "a release of debts calms the land");
        w.realm.points[hatti][1] = 200.f;
        CHECK(!s.enact(hatti, "send_envoy") && !s.enact(hatti, "send_envoy", hatti), "an envoy needs another court");
        const float o0 = s.opinion(mitanni, hatti);
        CHECK(s.enact(hatti, "send_envoy", mitanni) && s.opinion(mitanni, hatti) > o0, "an envoy wins the other king's favour");
        w.realm.points[hatti][1] = 0.f;
        w.realm.copper[hatti] = 100.f;
        CHECK(!s.court_gift(hatti, mitanni, 10.f) && w.realm.copper[hatti] == 100.f, "a gift needs messengers");
        w.realm.points[hatti][1] = 100.f;
        CHECK(s.court_gift(hatti, mitanni, 10.f) && w.realm.points[hatti][1] == 100.f - t.gift_cost, "a gift spends messengers");
    }

    {   // Chariots on the coast drive raiders off.
        World w = load(dir);
        Sim s(w);
        const RealmId seha = static_cast<RealmId>(w.realm_index("seha"));
        w.realm.guard[seha] = 12;
        CHECK(s.fire_event("raiders_repelled", seha) && w.realm.shock[seha] < 0.2f, "guarded, raiders do less harm");
        int land = -1, repel = -1;
        for (size_t d = 0; d < w.event_defs.size(); ++d) {
            if (w.event_defs[d].id == "raiders_land") land = static_cast<int>(d);
            if (w.event_defs[d].id == "raiders_repelled") repel = static_cast<int>(d);
        }
        bool guard_in_conds = false, guard_in_repel = false;
        for (auto& c : w.event_defs[static_cast<size_t>(land)].conds) guard_in_conds |= c.var == EvVar::Guard;
        for (auto& c : w.event_defs[static_cast<size_t>(repel)].conds) guard_in_repel |= c.var == EvVar::Guard;
        CHECK(guard_in_conds && guard_in_repel, "raids test the guard");
    }

    {   // Over the era AI kings spend from every pool.
        World w = load(dir);
        Sim s(w);
        int used[kPools] = {0, 0, 0};
        for (int y = 0; y < 450; ++y) {
            s.run_days(360);
            for (auto& e : w.events) {
                if (e.kind != EventKind::Decree) continue;
                for (auto& d : w.decrees) {   // which decree wrote this line?
                    std::string line = s.fill(d.text, e.realm, e.other);
                    line[0] = static_cast<char>(std::toupper(static_cast<unsigned char>(line[0])));
                    if (line == e.text) ++used[static_cast<int>(d.pool)];
                }
            }
            w.events.clear();
        }
        std::printf("      decrees: %d tablets, %d messengers, %d chariots\n", used[0], used[1], used[2]);
        CHECK(used[0] > 10 && used[1] > 10 && used[2] > 10 && used[0] + used[1] + used[2] < 1200,
              "AI kings enact decrees from every pool, but not every month");
    }

    {   // Culture and language
        World w = load(dir);
        CHECK(w.cultures.size() == 11, "loads 11 cultures");
        bool all = true;
        for (auto c : w.prov.culture) all &= c != kNoCulture;
        CHECK(all, "every province has a culture");
        auto culture_at = [&](const char* name) {
            int p = province_named(w, name);
            return p < 0 ? std::string("?") : w.cultures[w.prov.culture[p]].key;
        };
        CHECK(culture_at("Hattusa") == "hittite" && culture_at("Mycenae") == "greek" && culture_at("Enkomi") == "cypriot" &&
                  culture_at("Wilusa (Troy)") == "luwian" && culture_at("Washukanni") == "hurrian",
              "Hattusa speaks Hittite, Mycenae Greek, Enkomi Eteocypriot, Troy Luwian, Washukanni Hurrian");
        const CultureId luw = w.culture_index("luwian"), hit = w.culture_index("hittite"), gr = w.culture_index("greek"),
                        hur = w.culture_index("hurrian"), sea = w.culture_index("sea_peoples");
        CHECK(w.culture_distance(luw, hit) == 0.5f && w.culture_distance(gr, hur) == 1.f && w.culture_distance(gr, gr) == 0.f,
              "Luwian and Hittite are related languages; Greek and Hurrian are not");

        // Assimilation: a related minority merges in faster than an unrelated one; a majority newcomer takes over.
        World a = load(dir);
        Tuning calm; calm.drought_chance_per_month = 0.f; calm.aridity_peak = 0.f;
        a.event_defs.clear();
        const int hp = province_named(a, "Hattusa"), mp = province_named(a, "Mycenae"), tp = province_named(a, "Wilusa (Troy)");
        a.prov.minority_culture[hp] = luw; a.prov.minority[hp] = 0.3f;
        a.prov.minority_culture[mp] = hur; a.prov.minority[mp] = 0.3f;
        a.prov.minority_culture[tp] = gr; a.prov.minority[tp] = 0.6f;
        Sim sa(a, calm);
        sa.run_days(360 * 10);
        std::printf("      after 10 years: Luwians in Hattusa %.2f, Hurrians in Mycenae %.2f\n", a.prov.minority[hp], a.prov.minority[mp]);
        CHECK(a.prov.minority[hp] < a.prov.minority[mp] && a.prov.minority[mp] > 0.15f,
              "a related minority assimilates faster; an unrelated one lasts for generations");
        bool shift_noted = false;
        for (auto& e : a.events) shift_noted |= e.kind == EventKind::CultureShift && e.text.find("Wilusa (Troy) now speak Mycenaean Greek") != std::string::npos;
        CHECK(a.prov.culture[tp] == gr && shift_noted, "a newcomer majority changes the province's language, and the chronicle says so");

        // Refugees prefer neighbours who speak their language: a starving province between kin and strangers.
        World r;
        r.prov.resize(3); r.realm.resize(1);
        r.realm.key[0] = r.realm.name[0] = "test";
        r.cultures = {{"a", "A", "x"}, {"b", "B", "y"}};
        for (int i = 0; i < 3; ++i) {
            r.prov.id[i] = i; r.prov.name[i] = "p" + std::to_string(i); r.prov.owner[i] = 0;
            r.prov.farmers[i] = 10000.f; r.prov.grain_yield[i] = 30.f; r.prov.grain_store[i] = 2000.f;
            r.prov.x[i] = 30.f + i; r.prov.y[i] = 38.f;
        }
        r.prov.culture = {0, 0, 1};
        r.prov.grain_yield[0] = 0.f; r.prov.grain_store[0] = 0.f;   // province 0 starves
        r.build_adjacency({{0, 1}, {0, 2}});
        Sim sr(r, calm);
        float kin = 0.f, strangers = 0.f;
        for (int m = 0; m < 24; ++m) {
            const float d1 = r.prov.displaced[1], d2 = r.prov.displaced[2];
            sr.tick_month();
            kin += std::max(0.f, r.prov.displaced[1] - d1); strangers += std::max(0.f, r.prov.displaced[2] - d2);
        }
        std::printf("      refugees to kin %.0f, to strangers %.0f\n", kin, strangers);
        CHECK(kin > 2.f * strangers && strangers > 0.f, "refugees mostly go where their language is spoken");
        CHECK(r.prov.minority_culture[2] == 0 && r.prov.minority[2] > 0.f, "refugees among strangers become a minority");

        // Newcomers granted land settle on the coast as a minority of their own.
        World n = load(dir);
        Sim sn(n);
        const RealmId wil = static_cast<RealmId>(n.realm_index("wilusa"));
        sn.set_player(wil, true);
        sn.fire_event("settlers_sea", wil);
        sn.choose(n.pending.at(0).serial, 0);
        bool settled = false;
        for (size_t p = 0; p < n.prov.size(); ++p)
            if (n.prov.owner[p] == wil && n.prov.has_port[p]) settled |= n.prov.minority_culture[p] == sea && n.prov.minority[p] > 0.03f;
        CHECK(settled, "granting land to the Sea Peoples leaves a Sea Peoples minority on Wilusa's coast");
    }

    {   // Malformed event data is reported, not loaded.
        auto bad = [&](const std::string& events, const std::string& choices) {
            ReadFile disk = read_from_dir(dir);
            ReadFile read = [&](const std::string& name, std::string& out) {
                if (name == "events.csv") { out = events; return true; }
                if (name == "event_choices.csv") { out = choices; return true; }
                return disk(name, out);
            };
            World w;
            return load_world(read, w);
        };
        const std::string head = "id,realms,conditions,chance,cooldown_years,once,effects,title,text\n";
        const std::string chead = "event,label,effects,ai,result\n";
        CHECK(bad(head + "x,,food_raw>0.1,0.1,0,0,,T,\"a, b\"\n", chead + "x,A,granary*0.5,1,r\n").empty(),
              "a quoted field may hold commas");
        CHECK(!bad(head + "x,,food_raw>0.1,0.1,0,0,,T,t\n", chead + "x,A,gold+5,1,r\n").empty(), "an unknown effect is an error");
        CHECK(!bad(head + "x,,wealth>0.1,0.1,0,0,,T,t\n", chead).empty(), "an unknown condition is an error");
        CHECK(!bad(head + "x,,,0.1,0,0,,T,t\n", chead + "x,A,farmers+100,1,r\n").empty(), "people change only by '*'");
        CHECK(!bad(head + "x,,,0.1,0,0,,T,t\n", chead + "x,A,,1; brave+1,r\n").empty(), "an unknown trait in an AI weight is an error");
        CHECK(bad(head + "x,,,0.1,0,0,,T,t\n", chead + "x,A,,1; granary_months<12?-0.8,r\n").empty() &&
                  !bad(head + "x,,,0.1,0,0,,T,t\n", chead + "x,A,,1; wealth<12?-0.8,r\n").empty(),
              "AI weights may depend on the realm's state, with known values only");
    }

    if (argc > 2) {   // Province-ID map: every province is drawn, and named cities sit in their provinces.
        World w = load(dir);
        int W = 0, H = 0;
        std::vector<uint8_t> rgb;
        MapIndex m;
        std::string err = read_rle(argv[2], W, H, rgb) ? build_map_index(w, dir + "/map/definition.csv", rgb.data(), W, H, m)
                                                       : "could not read the map fixture";
        CHECK(err.empty(), err.empty() ? "builds the map index" : err.c_str());
        std::vector<int> pixels(w.prov.size(), 0);
        for (int y = 0; y < m.height; ++y)
            for (int x = 0; x < m.width; ++x) { int p = m.province_at(x, y); if (p >= 0) ++pixels[p]; }
        bool all_drawn = true;
        for (size_t p = 0; p < pixels.size(); ++p) all_drawn &= pixels[p] > 0;
        CHECK(all_drawn, "every province has pixels on the map");
        bool cities_ok = true;
        for (const char* name : {"Hattusa", "Mycenae", "Wilusa (Troy)", "Washukanni", "Enkomi", "Knossos"}) {
            int p = province_named(w, name);
            int x = int((w.prov.x[p] - m.lon0) / (m.lon1 - m.lon0) * m.width);
            int y = int((m.lat1 - w.prov.y[p]) / (m.lat1 - m.lat0) * m.height);
            if (p < 0 || m.province_at(x, y) != p) { cities_ok = false; std::printf("      misplaced: %s\n", name); }
        }
        CHECK(cities_ok, "Hattusa, Mycenae, Troy, Washukanni, Enkomi and Knossos land in their own provinces");
        CHECK(m.province_at(5, m.height - 5) == -1, "a corner outside the slice is not a province");
    }

    std::printf("\n%s (%d failure%s)\n", failures ? "TESTS FAILED" : "ALL TESTS PASSED", failures,
                failures == 1 ? "" : "s");
    return failures ? 1 : 0;
}
