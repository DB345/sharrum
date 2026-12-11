#include "sharrum/sim.h"

#include <algorithm>
#include <cmath>

namespace sharrum {

namespace {
float clamp01(float v) { return v < 0.f ? 0.f : (v > 1.f ? 1.f : v); }
}

Sim::Sim(World& w, Tuning t) : w_(w), t_(t) {
    auto& P = w_.prov; auto& R = w_.realm;
    // Derived starting values: land capacity per province, starting population per realm.
    for (size_t p = 0; p < P.size(); ++p)
        if (P.land_cap[p] <= 0.f) P.land_cap[p] = P.farmers[p] * t_.land_cap_mult;
    bool unset = true;
    for (float b : R.base_pop) unset &= b == 0.f;
    if (unset)
        for (size_t p = 0; p < P.size(); ++p)
            if (P.owner[p] != kNoRealm) R.base_pop[P.owner[p]] += P.farmers[p] + P.artisans[p];
    // splitmix64 of the seed for the other streams (xorshift must not start at 0)
    auto derive = [](uint64_t z) {
        z += 0x9E3779B97F4A7C15ULL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9ULL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBULL;
        z ^= z >> 31;
        return z ? z : 1;
    };
    if (w_.rng_people == 0) w_.rng_people = derive(w_.rng_state);
    if (w_.rng_events == 0) w_.rng_events = derive(w_.rng_state ^ 0xE7E47ULL);
    last_aid_ask_.assign(R.size(), World::kNever);
    if (w_.relation_base.size() != R.size() * R.size()) w_.relation_base.assign(R.size() * R.size(), 0.f);
    if (w_.pact.size() != R.size() * R.size()) w_.pact.assign(R.size() * R.size(), 0);
    noted_cut_.assign(R.size(), 0);
    bool empty = true;
    for (const auto& p : R.points) empty &= p[0] == 0.f && p[1] == 0.f && p[2] == 0.f;
    if (empty) for (auto& p : R.points) p.fill(t_.points_start);
    noted_tax_.assign(R.size(), 0);
    if (w_.event_last_year.size() != w_.event_defs.size() * R.size())
        w_.event_last_year.assign(w_.event_defs.size() * R.size(), World::kNever);
}

void Sim::set_player(RealmId r, bool is_player) {
    if (r < w_.realm.size()) w_.realm.player[r] = is_player ? 1 : 0;
}

void Sim::note(EventKind kind, RealmId r, std::string text) {
    if (!text.empty() && text[0] >= 'a' && text[0] <= 'z') text[0] = static_cast<char>(text[0] - 'a' + 'A');
    w_.events.push_back({w_.cal.year, w_.cal.day, kind, r, std::move(text)});
}

float Sim::rand01(uint64_t& state) {
    // xorshift64* — deterministic, so a seed reproduces a whole history (and every bug).
    uint64_t x = state;
    x ^= x >> 12; x ^= x << 25; x ^= x >> 27;
    state = x;
    return static_cast<float>((x * 0x2545F4914F6CDD1DULL) >> 40) / static_cast<float>(1ULL << 24);
}

// The Late Bronze Age dry period: harvests everywhere fall from about 1250 BCE,
// are worst 1180-1050 BCE, and recover by 950 BCE.
float Sim::aridity() const {
    const float y = static_cast<float>(-w_.cal.year), k = t_.aridity_peak;
    if (y >= 1250.f) return 0.f;
    if (y >= 1180.f) return k * (1250.f - y) / 70.f;
    if (y >= 1050.f) return k;
    if (y >= 950.f) return k * (y - 950.f) / 100.f;
    return 0.f;
}

void Sim::tick_day() {
    if (w_.cal.day % 30 == 0) tick_month();
    // Daily systems (army movement, sieges) will hook in here.
    if (++w_.cal.day >= 360) { w_.cal.day = 0; ++w_.cal.year; }
}

void Sim::run_days(int days) {
    for (int i = 0; i < days; ++i) tick_day();
}

void Sim::tick_month() {
    if (w_.cal.day == 0) succession_pass();  // once a year, before anyone sets policy
    points_pass();
    policy_pass();
    climate_pass();
    harvest_pass();
    palace_pass();
    trade_pass();
    bronze_pass();
    unrest_and_migration_pass();
    strain_pass();
    event_pass();
    decree_pass();
    diplomacy_pass();
}

void Sim::start_drought(float x, float y, float radius, float severity, int months) {
    w_.droughts.push_back({x, y, radius, clamp01(severity), 0.f, 0.f, months});
}

void Sim::raid_link(RealmId a, RealmId b, float damage) {
    for (auto& l : w_.links)
        if ((l.a == a && l.b == b) || (l.a == b && l.b == a)) l.health = clamp01(l.health - damage);
}

// ---- Rulers: everyone ages a year; old rulers may die and an heir takes the throne ----
// RNG order per realm: one death roll; on a death, two trait rolls, an age roll and (with a name pool) a name roll.
void Sim::succession_pass() {
    auto& R = w_.realm;
    constexpr int kTraits = static_cast<int>(Trait::Count);
    for (size_t r = 0; r < R.size(); ++r) {
        // The year just ended was lean if enough months went hungry before relief.
        R.lean_years[r] = R.lean_months[r] >= t_.lean_months_for_year ? R.lean_years[r] + 1 : 0;
        R.lean_months[r] = 0;
        Ruler& k = R.ruler[r];
        ++k.age;
        ++k.reign;
        const float risk = k.age < t_.death_risk_age
                               ? t_.death_risk_young
                               : std::min(t_.death_risk_max,
                                          t_.death_risk_young + (k.age - t_.death_risk_age) * t_.death_risk_per_year);
        if (rand01() >= risk) continue;
        const RealmId id = static_cast<RealmId>(r);
        std::string old = w_.ruler_title(id);
        int a = static_cast<int>(rand01() * kTraits) % kTraits;
        int b = static_cast<int>(rand01() * (kTraits - 1)) % (kTraits - 1);
        if (b >= a) ++b;
        k.traits[0] = static_cast<Trait>(a);
        k.traits[1] = static_cast<Trait>(b);
        k.age = t_.heir_age_min + static_cast<int>(rand01() * t_.heir_age_span);
        k.reign = 0;
        // hashed, not drawn: the climate stream stays as it was
        roll_skills(k, w_.rng_state ^ (static_cast<uint64_t>(r) << 40) ^ static_cast<uint64_t>(w_.cal.year + 100000));
        for (auto& m : w_.memories)   // the heir keeps part of his father's gratitude and grudges
            if (m.holder == r) m.value *= w_.memory_kinds[m.kind].inherit;
        if (!k.name_pool.empty()) {
            size_t n = static_cast<size_t>(rand01() * k.name_pool.size()) % k.name_pool.size();
            k.name_uses.resize(k.name_pool.size(), 0);
            k.name = k.name_pool[n];
            k.numeral = ++k.name_uses[n];
        } else {
            k.name.clear();
            k.numeral = 1;
        }
        // "Tushratta I of Mitanni dies." / "The King of Isuwa dies."
        const bool unnamed = old.rfind("the King of ", 0) == 0;
        std::string line = old + (unnamed ? "" : " of " + R.name[r]) + " dies. " + w_.ruler_title(id) +
                           " takes the throne (" + kTraitNames[a] + ", " + kTraitNames[b] + ").";
        note(EventKind::RulerDied, id, std::move(line));
    }
}

// ---- AI policy: each non-player realm moves tax, rations and relief toward targets its ruler's traits set ----
void Sim::policy_pass() {
    auto& R = w_.realm;
    const Tuning& t = t_;
    for (size_t r = 0; r < R.size(); ++r) {
        if (R.player[r]) continue;
        const Ruler& k = R.ruler[r];
        // Months of palace spending the granary holds, using last month's staff need and relief.
        const float months = R.granary[r] / std::max(1.f, R.staff_need[r] + R.relief_given[r]);
        const float crisis = std::max(R.food_raw[r], R.avg_unrest[r]);

        float tax = t.ai_tax_base + (k.has(Trait::Ambitious) ? t.ai_tax_ambitious : 0.f) +
                    (k.has(Trait::Builder) ? t.ai_tax_builder : 0.f) + (k.has(Trait::Cautious) ? t.ai_tax_cautious : 0.f) +
                    (k.has(Trait::Generous) ? t.ai_tax_generous : 0.f);
        if (crisis > t.ai_crisis_at) {
            float cut = t.ai_crisis_tax_cut * std::min(1.f, crisis * t.ai_crisis_scale);
            if (k.has(Trait::Generous)) cut *= t.ai_cut_generous;
            if (k.has(Trait::Proud) || k.has(Trait::Ambitious)) cut *= t.ai_cut_proud;
            tax -= cut;
        }
        tax = std::clamp(tax, t.ai_tax_min, t.ai_tax_max);

        const float relief = t.relief_rate + (k.has(Trait::Generous) ? t.ai_relief_generous : 0.f) +
                             (k.has(Trait::Pious) ? t.ai_relief_pious : 0.f) +
                             (k.has(Trait::Paranoid) ? t.ai_relief_paranoid : 0.f) +
                             (k.has(Trait::Ambitious) ? t.ai_relief_ambitious : 0.f);

        const bool proud = k.has(Trait::Proud);
        float ration = t.full_ration;
        if (months < (k.has(Trait::Cautious) ? t.ai_ration_cut_months_cautious : t.ai_ration_cut_months))
            ration = t.full_ration * (proud ? t.ai_ration_cut_proud : t.ai_ration_cut);
        if (months < t.ai_ration_famine_months)
            ration = t.full_ration * (proud ? t.ai_ration_famine_proud : t.ai_ration_famine);

        R.tax_rate[r] += (tax - R.tax_rate[r]) * t.ai_tax_step;
        R.relief[r] += (relief - R.relief[r]) * t.ai_relief_step;
        R.ration[r] += (ration - R.ration[r]) * t.ai_ration_step;

        const RealmId id = static_cast<RealmId>(r);
        if (R.ration[r] < t.full_ration * t.ai_note_ration_cut && !noted_cut_[r]) {
            noted_cut_[r] = 1;
            note(EventKind::RationsCut, id, w_.ruler_title(id) + " cuts the palace rations of " + R.name[r] + ".");
        }
        if (R.ration[r] > t.full_ration * t.ai_note_ration_restored && noted_cut_[r]) {
            noted_cut_[r] = 0;
            note(EventKind::RationsRestored, id, w_.ruler_title(id) + " restores full palace rations.");
        }
        if (R.tax_rate[r] < t.ai_note_tax_light && !noted_tax_[r]) {
            noted_tax_[r] = 1;
            note(EventKind::TaxLightened, id, w_.ruler_title(id) + " lightens the grain tax to feed the villages.");
        }
        if (R.tax_rate[r] > t.ai_note_tax_reset && noted_tax_[r]) noted_tax_[r] = 0;
    }
}

// ---- Climate: the era's dry trend plus drifting drought cells scale each harvest ----
void Sim::climate_pass() {
    auto& P = w_.prov;
    if (!P.size()) return;
    if (rand01() < t_.drought_chance_per_month) {
        size_t p = static_cast<size_t>(rand01() * P.size()) % P.size();
        w_.droughts.push_back({P.x[p], P.y[p], 2.0f + rand01() * 4.0f, 0.25f + rand01() * 0.35f,
                               (rand01() - 0.5f) * 0.3f, (rand01() - 0.5f) * 0.3f,
                               6 + static_cast<int>(rand01() * 30)});
    }
    for (auto& d : w_.droughts) { d.x += d.dx; d.y += d.dy; --d.months_left; }
    w_.droughts.erase(std::remove_if(w_.droughts.begin(), w_.droughts.end(),
                                     [](const DroughtCell& d) { return d.months_left <= 0; }),
                      w_.droughts.end());
    const float dry = 1.0f - aridity();
    for (size_t p = 0; p < P.size(); ++p) {
        float m = dry;
        for (const auto& d : w_.droughts) {
            float dx = P.x[p] - d.x, dy = P.y[p] - d.y;
            float dist = std::sqrt(dx * dx + dy * dy);
            if (dist < d.radius) m *= 1.0f - d.severity * (1.0f - dist / d.radius);
        }
        P.climate_mult[p] = m;
    }
}

// ---- Grain: farmers grow (with diminishing returns past land capacity), the palace taxes, people eat ----
void Sim::harvest_pass() {
    auto& P = w_.prov; auto& R = w_.realm;
    for (size_t p = 0; p < P.size(); ++p) {
        P.grain_store[p] *= 1.f - t_.spoil_local;
        // A province with almost no one left is abandoned; settlers can return later.
        if (P.farmers[p] + P.artisans[p] + P.displaced[p] + P.palace_staff[p] < 100.f)
            P.farmers[p] = P.artisans[p] = P.displaced[p] = P.palace_staff[p] = 0.f;
        float f = P.farmers[p], cap = P.land_cap[p];
        float working = f <= cap ? f * (1.f + t_.best_land_bonus * (1.f - (cap > 0.f ? f / cap : 1.f)))
                                 : cap + (f - cap) * t_.over_cap_yield;
        float produced = working / 1000.f * P.grain_yield[p] *
                         kTerrainYield[static_cast<int>(P.terrain[p])] * P.climate_mult[p];
        RealmId o = P.owner[p];
        float taxed = (o != kNoRealm) ? produced * R.tax_rate[o] : 0.f;
        if (o != kNoRealm) R.granary[o] += taxed;
        P.grain_store[p] += produced - taxed;
        float eat = (P.farmers[p] + P.artisans[p] + P.displaced[p]) / 1000.f * t_.ration_per_1000_pop;
        float got = std::min(eat, P.grain_store[p]);
        P.grain_store[p] -= got;
        P.eat_need[p] = eat;
        P.hunger[p] = eat > 0.f ? (eat - got) / eat : 0.f;
    }
    for (size_t r = 0; r < R.size(); ++r) R.granary[r] *= 1.f - t_.spoil_granary;
}

// ---- Palace economy: rations for palace staff, then famine relief for hungry provinces ----
// Cut rations (austerity) save grain but count partly toward staff leaving, unrest and Strain.
void Sim::palace_pass() {
    auto& P = w_.prov; auto& R = w_.realm;
    std::vector<float> staff(R.size(), 0.f);
    for (size_t p = 0; p < P.size(); ++p)
        if (P.owner[p] != kNoRealm) staff[P.owner[p]] += P.palace_staff[p];
    std::vector<float> budget(R.size()), reserve(R.size()), leave_rate(R.size());
    for (size_t r = 0; r < R.size(); ++r) {
        float need = staff[r] / 1000.f * R.ration[r];
        float paid = std::min(need, R.granary[r]);
        R.granary[r] -= paid;
        R.ration_shortfall[r] = need > 0 ? 1.f - paid / need : 0.f;
        R.staff_need[r] = staff[r] / 1000.f * t_.full_ration;
        R.austerity[r] = clamp01(1.f - R.ration[r] / t_.full_ration);
        leave_rate[r] = clamp01(R.ration_shortfall[r] + R.austerity[r] * t_.austerity_leave) * t_.staff_leave_rate;
        budget[r] = R.granary[r] * R.relief[r];
        reserve[r] = staff[r] / 1000.f * R.ration[r] * 12.f * t_.relief_reserve;
    }
    std::vector<float> need(R.size(), 0.f), missing(R.size(), 0.f), raw(R.size(), 0.f), given(R.size(), 0.f);
    for (size_t p = 0; p < P.size(); ++p) {
        RealmId o = P.owner[p];
        if (o == kNoRealm) continue;
        float leave = P.palace_staff[p] * leave_rate[o];
        P.palace_staff[p] -= leave;
        P.displaced[p] += leave;
        // Famine relief: the palace opens its granary, within a monthly budget and above its reserve.
        float gap = P.hunger[p] * P.eat_need[p];
        raw[o] += gap;
        if (gap > 0.f) {
            float give = std::min({gap, budget[o], std::max(0.f, R.granary[o] - reserve[o])});
            R.granary[o] -= give; budget[o] -= give; given[o] += give; gap -= give;
            P.hunger[p] = P.eat_need[p] > 0.f ? gap / P.eat_need[p] : 0.f;
        }
        need[o] += P.eat_need[p];
        missing[o] += gap;
    }
    for (size_t r = 0; r < R.size(); ++r) {
        R.food_shortfall[r] = need[r] > 0 ? missing[r] / need[r] : 0.f;
        R.food_raw[r] = need[r] > 0 ? raw[r] / need[r] : 0.f;
        R.relief_given[r] = given[r];
    }
}

// ---- Trade: tin enters on the eastern road, copper from mines; both diffuse along links ----
void Sim::trade_pass() {
    auto& P = w_.prov; auto& R = w_.realm;
    for (size_t r = 0; r < R.size(); ++r)
        if (R.tin_source[r]) R.tin[r] += t_.tin_income_per_source;
    for (size_t p = 0; p < P.size(); ++p)
        if (P.owner[p] != kNoRealm) R.copper[P.owner[p]] += P.copper[p];

    std::vector<float> health_sum(R.size(), 0.f), link_count(R.size(), 0.f);
    for (auto& l : w_.links) {
        const float cap = l.capacity * l.health;
        auto flow = [&](std::vector<float>& stock, float c) {
            float diff = stock[l.a] - stock[l.b];
            float f = std::clamp(diff * 0.5f, -c, c);
            stock[l.a] -= f; stock[l.b] += f;
        };
        flow(R.tin, cap * t_.tin_cargo_share);
        flow(R.copper, cap);
        health_sum[l.a] += l.health; health_sum[l.b] += l.health;
        link_count[l.a] += 1.f; link_count[l.b] += 1.f;
        // recover after this month's flow; sworn brothers repair the road between them faster
        l.health = clamp01(l.health + t_.link_recovery * (w_.has_pact(l.a, l.b) ? t_.pact_link_recovery : 1.f));
    }
    for (size_t r = 0; r < R.size(); ++r)
        R.trade_disruption[r] = link_count[r] > 0 ? 1.f - health_sum[r] / link_count[r] : 0.f;

    // Metal beyond a year's working is traded on, out of the region, or made into goods: stocks stay
    // small enough that a realm cut off from the trade routes runs short within a year or two.
    std::vector<float> artisans(R.size(), 0.f);
    for (size_t p = 0; p < P.size(); ++p)
        if (P.owner[p] != kNoRealm) artisans[P.owner[p]] += P.artisans[p];
    for (size_t r = 0; r < R.size(); ++r) {
        const float bronze = artisans[r] / 1000.f * t_.bronze_need_per_1000_artisans * R.bronze_need_mult[r] *
                             t_.metal_reserve_months;
        const float tin_keep = bronze * t_.tin_to_bronze, cu_keep = bronze * (1.f - t_.tin_to_bronze);
        if (R.tin[r] > tin_keep) R.tin[r] -= (R.tin[r] - tin_keep) * t_.metal_export_rate;
        if (R.copper[r] > cu_keep) R.copper[r] -= (R.copper[r] - cu_keep) * t_.metal_export_rate;
    }
}

// ---- Bronze: smiths alloy tin + copper for the realm's artisans ----
void Sim::bronze_pass() {
    auto& P = w_.prov; auto& R = w_.realm;
    std::vector<float> artisans(R.size(), 0.f);
    for (size_t p = 0; p < P.size(); ++p)
        if (P.owner[p] != kNoRealm) artisans[P.owner[p]] += P.artisans[p];
    const float tin_share = t_.tin_to_bronze, cu_share = 1.f - t_.tin_to_bronze;
    for (size_t r = 0; r < R.size(); ++r) {
        float need = artisans[r] / 1000.f * t_.bronze_need_per_1000_artisans * R.bronze_need_mult[r];
        float want = std::max(0.f, need * 2.f - R.bronze[r]);  // keep ~one month in reserve
        float can = std::min(R.tin[r] / tin_share, R.copper[r] / cu_share);
        float make = std::min(want, can);
        R.tin[r] -= make * tin_share; R.copper[r] -= make * cu_share; R.bronze[r] += make;
        float used = std::min(need, R.bronze[r]);
        R.bronze[r] -= used;
        R.bronze_shortfall[r] = need > 0 ? 1.f - used / need : 0.f;
    }
}

// ---- People: hunger breeds unrest, flight and famine; plenty brings growth and resettlement ----
void Sim::unrest_and_migration_pass() {
    auto& P = w_.prov; auto& R = w_.realm;
    std::vector<float> unrest_sum(R.size(), 0.f), count(R.size(), 0.f), pop(R.size(), 0.f);
    std::vector<float> incoming(P.size(), 0.f);
    struct Arrival { uint32_t p; CultureId c; float n; };
    std::vector<Arrival> arrivals;
    auto flee_weight = [&](CultureId from, CultureId to) {
        const float d = w_.culture_distance(from, to);
        return d == 0.f ? 1.f : (d < 1.f ? t_.flee_related : t_.flee_foreign);
    };
    for (size_t p = 0; p < P.size(); ++p) {
        RealmId o = P.owner[p];
        float hunger = P.hunger[p];
        float ration_gap =
            (o != kNoRealm) ? clamp01(R.ration_shortfall[o] + R.austerity[o] * t_.austerity_unrest) : 0.f;
        const float bronze_gap = (o != kNoRealm) ? R.bronze_shortfall[o] : 0.f;
        P.unrest[p] = clamp01(P.unrest[p] + hunger * t_.unrest_from_hunger + ration_gap * t_.ration_gap_unrest +
                              bronze_gap * t_.bronze_unrest - t_.unrest_decay);
        const float minority_gap = P.minority[p] * w_.culture_distance(P.culture[p], P.minority_culture[p]);
        P.unrest[p] = clamp01(P.unrest[p] + minority_gap * (t_.minority_unrest + hunger * t_.minority_unrest_hunger));
        float fled = P.farmers[p] * hunger * t_.flee_rate;
        uint32_t a0 = P.adj_offset[p], a1 = P.adj_offset[p + 1];
        if (fled > 0.f && a1 > a0) {
            P.farmers[p] -= fled;
            // Refugees go where people speak their language, if they can.
            float total = 0.f;
            for (uint32_t a = a0; a < a1; ++a) total += flee_weight(P.culture[p], P.culture[P.adj[a]]);
            float roll = rand01(w_.rng_people) * total;
            uint32_t pick = a1 - 1;
            for (uint32_t a = a0; a < a1; ++a) {
                roll -= flee_weight(P.culture[p], P.culture[P.adj[a]]);
                if (roll < 0.f) { pick = a; break; }
            }
            incoming[P.adj[pick]] += fled;
            arrivals.push_back({P.adj[pick], P.culture[p], fled});
        }
        // Refugees take up farming where there is food, or free land to work even in hard times.
        if (hunger == 0.f || P.farmers[p] < P.land_cap[p]) {
            float settle = P.displaced[p] * t_.settle_rate;
            P.displaced[p] -= settle; P.farmers[p] += settle;
        }
        if (hunger == 0.f) {
            float month_eat = (P.farmers[p] + P.artisans[p] + P.displaced[p]) / 1000.f * t_.ration_per_1000_pop;
            if (P.grain_store[p] >= 2.f * month_eat && P.farmers[p] < P.land_cap[p] * 1.1f) {
                float grow = P.farmers[p] * t_.growth_rate + P.land_cap[p] * t_.resettle_rate;
                if (P.farmers[p] < 100.f) grow = std::max(grow, 150.f);  // a village resettles empty land
                P.farmers[p] += grow;
            }
        } else {
            const float dying = 1.f - hunger * t_.famine_rate;
            P.farmers[p] *= dying; P.displaced[p] *= dying; P.artisans[p] *= dying;
        }
        if (o != kNoRealm) {
            unrest_sum[o] += P.unrest[p]; count[o] += 1.f;
            pop[o] += P.farmers[p] + P.artisans[p];
        }
    }
    for (const auto& a : arrivals) arrive(a.p, a.c, a.n);
    for (size_t p = 0; p < P.size(); ++p) P.displaced[p] += incoming[p];
    culture_pass();
    for (size_t r = 0; r < R.size(); ++r) {
        R.avg_unrest[r] = count[r] > 0 ? unrest_sum[r] / count[r] : 0.f;
        // pop[] was summed before this month's arrivals; the gap is tiny and keeps the pass single.
        R.base_pop[r] = std::max(R.base_pop[r], pop[r]);
        R.decline[r] = R.base_pop[r] > 0 ? clamp01(1.f - pop[r] / R.base_pop[r]) : 0.f;
    }
}

// ---- Culture: newcomers mix into a province's minority; minorities assimilate, or become the majority ----
void Sim::arrive(size_t p, CultureId c, float n) {
    auto& P = w_.prov;
    if (n <= 0.f) return;
    const float pop = P.farmers[p] + P.artisans[p] + P.displaced[p] + P.palace_staff[p];
    float mino = P.minority[p] * pop;
    if (c != P.culture[p]) {
        // A new language replaces a minority that has nearly merged in; otherwise newcomers join the minority.
        if (P.minority_culture[p] == kNoCulture || P.minority[p] < t_.minority_min * 10.f) P.minority_culture[p] = c;
        mino += n;
    }
    P.minority[p] = clamp01(mino / (pop + n));
}

void Sim::culture_pass() {
    auto& P = w_.prov;
    for (size_t p = 0; p < P.size(); ++p) {
        if (P.minority_culture[p] == kNoCulture) continue;
        const float d = w_.culture_distance(P.culture[p], P.minority_culture[p]);
        P.minority[p] -= P.minority[p] * (d < 1.f ? t_.assimilate_related : t_.assimilate_foreign);
        if (P.minority[p] > t_.culture_shift_at) {
            std::swap(P.culture[p], P.minority_culture[p]);
            P.minority[p] = 1.f - P.minority[p];
            const RealmId o = P.owner[p];
            if (P.culture[p] < w_.cultures.size())
                note(EventKind::CultureShift, o, "The people of " + P.name[p] + " now speak " + w_.cultures[P.culture[p]].name + ".");
        }
        if (P.minority[p] < t_.minority_min) { P.minority[p] = 0.f; P.minority_culture[p] = kNoCulture; }
    }
}

// ---- Strain: the single collapse meter per realm (0..100), smoothed ----
void Sim::strain_pass() {
    auto& R = w_.realm;
    for (size_t r = 0; r < R.size(); ++r) {
        float target = t_.strain_w_food * R.food_shortfall[r] + t_.strain_w_bronze * R.bronze_shortfall[r] +
                       t_.strain_w_ration * clamp01(R.ration_shortfall[r] + R.austerity[r] * t_.austerity_strain) +
                       t_.strain_w_trade * R.trade_disruption[r] +
                       t_.strain_w_unrest * R.avg_unrest[r] + t_.strain_w_decline * R.decline[r] +
                       t_.strain_w_shock * R.shock[r];
        R.shock[r] = std::max(0.f, R.shock[r] - t_.shock_decay);
        R.strain[r] = std::clamp(0.7f * R.strain[r] + 0.3f * target, 0.f, 100.f);
    }
}

// ---- Events: each month, events whose conditions hold in a realm may fire there ----
// RNG (the event stream) order: for each event in file order (letters excepted), for each eligible realm in index order, one chance roll while the
// conditions hold; on firing in an AI realm, one choice roll. Pending player events that time out roll as the AI.
float Sim::event_var(EvVar v, RealmId r, RealmId other) const {
    const auto& R = w_.realm;
    switch (v) {
        case EvVar::FoodRaw: return R.food_raw[r];
        case EvVar::FoodShortfall: return R.food_shortfall[r];
        case EvVar::Unrest: return R.avg_unrest[r];
        case EvVar::Strain: return R.strain[r];
        case EvVar::GranaryMonths: return R.granary[r] / std::max(1.f, R.staff_need[r] + R.relief_given[r]);
        case EvVar::Tin: return R.tin[r];
        case EvVar::BronzeShortfall: return R.bronze_shortfall[r];
        case EvVar::TradeDisruption: return R.trade_disruption[r];
        case EvVar::Decline: return R.decline[r];
        case EvVar::Austerity: return R.austerity[r];
        case EvVar::LeanYears: return static_cast<float>(R.lean_years[r]);
        case EvVar::RulerAge: return static_cast<float>(R.ruler[r].age);
        case EvVar::Reign: return static_cast<float>(R.ruler[r].reign);
        case EvVar::Year: return static_cast<float>(w_.cal.year);
        case EvVar::Aridity: return aridity();
        case EvVar::Ports: {
            float n = 0.f;
            for (size_t p = 0; p < w_.prov.size(); ++p) n += w_.prov.owner[p] == r && w_.prov.has_port[p];
            return n;
        }
        case EvVar::TinSource: return R.tin_source[r];
        case EvVar::Shock: return R.shock[r];
        case EvVar::Tablets: return R.points[r][0];
        case EvVar::Messengers: return R.points[r][1];
        case EvVar::Chariots: return R.points[r][2];
        case EvVar::Guard: return static_cast<float>(R.guard[r]);
        case EvVar::Opinion: return other < R.size() ? opinion(r, other) : 0.f;
        case EvVar::TheirOpinion: return other < R.size() ? opinion(other, r) : 0.f;
        case EvVar::Pact: return other < R.size() && w_.has_pact(r, other) ? 1.f : 0.f;
        case EvVar::Pacts: {
            float n = 0.f;
            for (size_t b = 0; b < R.size(); ++b) n += w_.has_pact(r, static_cast<RealmId>(b));
            return n;
        }
        case EvVar::Minority: {   // share of the realm's people who are an unassimilated minority
            float m = 0.f, n = 0.f;
            for (size_t p = 0; p < w_.prov.size(); ++p) {
                if (w_.prov.owner[p] != r) continue;
                const float pop = w_.prov.farmers[p] + w_.prov.artisans[p];
                m += w_.prov.minority[p] * pop; n += pop;
            }
            return n > 0.f ? m / n : 0.f;
        }
        default: return 0.f;
    }
}

bool Sim::condition_holds(const EvCond& c, RealmId r, RealmId other) const {
    const float v = event_var(c.var, r, other);
    switch (c.op) {
        case '<': return v < c.value;
        case '>': return v > c.value;
        case 'l': return v <= c.value;
        case 'g': return v >= c.value;
        case '=': return v == c.value;
    }
    return false;
}

bool Sim::event_conditions_hold(const EventDef& e, RealmId r) const {
    for (const auto& c : e.conds)
        if (!condition_holds(c, r, kNoRealm)) return false;
    return true;
}

std::string Sim::fill(const std::string& text, RealmId r, RealmId other) const {
    std::string out;
    const bool has_other = other < w_.realm.size();
    for (size_t i = 0; i < text.size();) {
        if (has_other && text.compare(i, 13, "{other_ruler}") == 0) { out += w_.ruler_title(other); i += 13; }
        else if (has_other && text.compare(i, 12, "{other_king}") == 0) { out += w_.king_of(other); i += 12; }
        else if (has_other && text.compare(i, 7, "{other}") == 0) { out += w_.realm.name[other]; i += 7; }
        else if (text.compare(i, 7, "{ruler}") == 0) { out += w_.ruler_title(r); i += 7; }
        else if (text.compare(i, 7, "{realm}") == 0) { out += w_.realm.name[r]; i += 7; }
        else out += text[i++];
    }
    return out;
}

void Sim::event_pass() {
    auto& R = w_.realm;
    const size_t nr = R.size();
    for (size_t r = 0; r < nr; ++r)
        if (R.food_raw[r] > t_.lean_food_raw) ++R.lean_months[r];

    // Player events nobody answered are decided as the AI would.
    for (size_t i = 0; i < w_.pending.size();) {
        PendingEvent& pe = w_.pending[i];
        if (++pe.months_waiting < t_.event_timeout_months) { ++i; continue; }
        const PendingEvent done = pe;
        w_.pending.erase(w_.pending.begin() + static_cast<long>(i));
        resolve(done.def, done.realm, ai_choice(w_.event_defs[done.def], done.realm, done.other), done.other);
    }

    std::vector<uint8_t> busy(nr, 0);   // one event per realm per month; a player realm waits for its answer
    for (const auto& pe : w_.pending) busy[pe.realm] = 1;
    for (size_t d = 0; d < w_.event_defs.size(); ++d) {
        const EventDef& e = w_.event_defs[d];
        if (e.letter) continue;   // letters are written by diplomacy_pass
        for (size_t r = 0; r < nr; ++r) {
            if (busy[r]) continue;
            if (!e.realms.empty() && std::find(e.realms.begin(), e.realms.end(), r) == e.realms.end()) continue;
            const int last = w_.event_last_year[d * nr + r];
            if (last != World::kNever && (e.once || w_.cal.year - last < std::max(1, e.cooldown_years))) continue;
            const RealmId id = static_cast<RealmId>(r);
            if (!event_conditions_hold(e, id)) continue;
            if (rand01(w_.rng_events) >= e.chance) continue;
            busy[r] = 1;
            fire(static_cast<uint16_t>(d), id);
        }
    }
}

void Sim::fire(uint16_t d, RealmId r, RealmId other) {
    const EventDef& e = w_.event_defs[d];
    w_.event_last_year[d * w_.realm.size() + r] = w_.cal.year;
    apply(e.effects, r, other);
    if (e.choices.empty()) {
        std::string line = fill(e.text, r, other);
        if (!line.empty() && line[0] >= 'a' && line[0] <= 'z') line[0] = static_cast<char>(line[0] - 'a' + 'A');
        note(EventKind::Event, r, e.title + ". " + line);
        return;
    }
    if (w_.realm.player[r]) w_.pending.push_back({w_.next_event_serial++, d, r, other, 0});
    else resolve(d, r, ai_choice(e, r, other), other);
}

bool Sim::fire_letter(const std::string& id, RealmId r, RealmId other) {
    if (r >= w_.realm.size() || other >= w_.realm.size() || r == other) return false;
    for (size_t d = 0; d < w_.event_defs.size(); ++d)
        if (w_.event_defs[d].id == id) { fire(static_cast<uint16_t>(d), r, other); return true; }
    return false;
}

bool Sim::fire_event(const std::string& id, RealmId r) {
    if (r >= w_.realm.size()) return false;
    for (size_t d = 0; d < w_.event_defs.size(); ++d)
        if (w_.event_defs[d].id == id) {
            if (w_.event_defs[d].letter) return false;   // a letter needs a writer: fire_letter
            fire(static_cast<uint16_t>(d), r);
            return true;
        }
    return false;
}

int Sim::ai_choice(const EventDef& e, RealmId r, RealmId other) {
    std::vector<float> wt(e.choices.size());
    float sum = 0.f;
    for (size_t i = 0; i < e.choices.size(); ++i) {
        const auto& c = e.choices[i];
        wt[i] = std::max(t_.event_ai_min_weight, ai_weight(c.ai_base, c.ai_traits, c.ai_conds, r, other));
        sum += wt[i];
    }
    float roll = rand01(w_.rng_events) * sum;
    for (size_t i = 0; i < wt.size(); ++i) {
        if (roll < wt[i]) return static_cast<int>(i);
        roll -= wt[i];
    }
    return static_cast<int>(wt.size()) - 1;
}

bool Sim::choose(int serial, int choice) {
    for (size_t i = 0; i < w_.pending.size(); ++i) {
        const PendingEvent pe = w_.pending[i];
        if (pe.serial != serial) continue;
        if (choice < 0 || choice >= static_cast<int>(w_.event_defs[pe.def].choices.size())) return false;
        w_.pending.erase(w_.pending.begin() + static_cast<long>(i));
        resolve(pe.def, pe.realm, choice, pe.other);
        return true;
    }
    return false;
}

void Sim::resolve(uint16_t d, RealmId r, int choice, RealmId other) {
    const EventDef& e = w_.event_defs[d];
    const EventChoice& c = e.choices[static_cast<size_t>(choice)];
    apply(c.effects, r, other);   // the chronicle names the ruler who chose, so note after effects that cannot kill him
    std::string line = fill(c.result.empty() ? c.label : c.result, r, other);
    if (!line.empty() && line[0] >= 'a' && line[0] <= 'z') line[0] = static_cast<char>(line[0] - 'a' + 'A');
    note(e.letter ? EventKind::Letter : EventKind::Event, r, e.title + ". " + line);
    if (e.letter) w_.events.back().other = other;
}

void Sim::apply(const std::vector<EvEffect>& effects, RealmId r, RealmId other) {
    auto& P = w_.prov; auto& R = w_.realm;
    auto change = [](float& x, const EvEffect& f) {
        x = f.op == '*' ? x * f.value : (f.op == '=' ? f.value : x + f.value);
        if (x < 0.f) x = 0.f;
    };
    for (const auto& f : effects) {
        switch (f.target) {
            case EvTarget::Granary: change(R.granary[r], f); break;
            case EvTarget::Tin: change(R.tin[r], f); break;
            case EvTarget::Copper: change(R.copper[r], f); break;
            case EvTarget::Bronze: change(R.bronze[r], f); break;
            case EvTarget::Shock: change(R.shock[r], f); R.shock[r] = clamp01(R.shock[r]); break;
            case EvTarget::Tax: change(R.tax_rate[r], f); R.tax_rate[r] = clamp01(R.tax_rate[r]); break;
            case EvTarget::BronzeNeed: change(R.bronze_need_mult[r], f); break;
            case EvTarget::Links:
                for (auto& l : w_.links)
                    if (l.a == r || l.b == r) { change(l.health, f); l.health = clamp01(l.health); }
                break;
            case EvTarget::Drought: {
                const ProvinceId c = R.capital[r];
                start_drought(P.x[c], P.y[c], t_.event_drought_radius, f.value, t_.event_drought_months);
                break;
            }
            case EvTarget::Feed: {   // hand out this share of the granary to the villages, by how much they eat
                float eat = 0.f;
                for (size_t p = 0; p < P.size(); ++p) if (P.owner[p] == r) eat += P.farmers[p] + P.artisans[p] + P.displaced[p];
                const float give = R.granary[r] * clamp01(f.value);
                if (eat <= 0.f) break;
                R.granary[r] -= give;
                for (size_t p = 0; p < P.size(); ++p)
                    if (P.owner[p] == r) P.grain_store[p] += give * (P.farmers[p] + P.artisans[p] + P.displaced[p]) / eat;
                break;
            }
            case EvTarget::SendGrain:
                if (other < R.size()) send_grain(r, other, R.granary[r] * clamp01(f.value));   // remembered, and noted
                break;
            case EvTarget::Memory:
                if (other < R.size()) add_memory(other, r, f.memory, f.value);
                break;
            case EvTarget::Pact:
                if (other < R.size()) {
                    if (f.value > 0.f) set_pact(r, other, true);
                    else if (w_.has_pact(r, other)) break_pact(r, other);
                }
                break;
            case EvTarget::Tablets: case EvTarget::Messengers: case EvTarget::Chariots: {
                float& pts = R.points[r][static_cast<int>(f.target) - static_cast<int>(EvTarget::Tablets)];
                change(pts, f);
                pts = std::min(pts, t_.points_cap);
                break;
            }
            case EvTarget::Guard: {
                float g = static_cast<float>(R.guard[r]);
                change(g, f);
                R.guard[r] = static_cast<int>(g + 0.5f);
                break;
            }
            case EvTarget::Minority:
                for (size_t p = 0; p < P.size(); ++p)
                    if (P.owner[p] == r) { change(P.minority[p], f); P.minority[p] = clamp01(P.minority[p]); }
                break;
            case EvTarget::Newcomers: {   // settle on the coast if the realm has one, else anywhere
                bool coast = false;
                for (size_t p = 0; p < P.size(); ++p) coast |= P.owner[p] == r && P.has_port[p];
                for (size_t p = 0; p < P.size(); ++p) {
                    if (P.owner[p] != r || (coast && !P.has_port[p])) continue;
                    const float n = P.farmers[p] * f.value;
                    arrive(p, f.culture, n);
                    P.farmers[p] += n;
                }
                break;
            }
            default:   // province values, across the realm
                for (size_t p = 0; p < P.size(); ++p) {
                    if (P.owner[p] != r) continue;
                    if (f.target == EvTarget::Unrest) { change(P.unrest[p], f); P.unrest[p] = clamp01(P.unrest[p]); }
                    else if (f.target == EvTarget::Farmers) change(P.farmers[p], f);
                    else if (f.target == EvTarget::Staff) change(P.palace_staff[p], f);
                    else if (f.target == EvTarget::Artisans) change(P.artisans[p], f);
                }
        }
    }
}

}  // namespace sharrum
