#include "sharrum/world.h"

#include <algorithm>

namespace sharrum {

void Provinces::resize(size_t n) {
    id.resize(n); name.resize(n); owner.resize(n, kNoRealm); terrain.resize(n, Terrain::Plains);
    x.resize(n); y.resize(n);
    farmers.resize(n); palace_staff.resize(n); artisans.resize(n); displaced.resize(n);
    grain_yield.resize(n); grain_store.resize(n); copper.resize(n);
    has_palace.resize(n); has_port.resize(n);
    unrest.resize(n); climate_mult.resize(n, 1.0f);
    land_cap.resize(n); eat_need.resize(n); hunger.resize(n);
    culture.resize(n, kNoCulture); minority_culture.resize(n, kNoCulture); minority.resize(n);
}

void Realms::resize(size_t n) {
    key.resize(n); name.resize(n); capital.resize(n); tin_source.resize(n);
    granary.resize(n); tin.resize(n); copper.resize(n); bronze.resize(n);
    tax_rate.resize(n, 0.2f); ration.resize(n, 18.0f); relief.resize(n, 0.15f); player.resize(n); ruler.resize(n); culture.resize(n, kNoCulture);
    food_shortfall.resize(n); bronze_shortfall.resize(n); ration_shortfall.resize(n);
    trade_disruption.resize(n); avg_unrest.resize(n); decline.resize(n); base_pop.resize(n); strain.resize(n);
    austerity.resize(n); food_raw.resize(n); staff_need.resize(n); relief_given.resize(n);
    shock.resize(n); bronze_need_mult.resize(n, 1.f); lean_months.resize(n); lean_years.resize(n);
    points.resize(n, {0.f, 0.f, 0.f}); guard.resize(n);
}

void World::build_adjacency(const std::vector<std::pair<uint32_t, uint32_t>>& edges) {
    const size_t n = prov.size();
    std::vector<std::vector<uint32_t>> lists(n);
    for (auto [a, b] : edges) {
        if (a >= n || b >= n || a == b) continue;
        lists[a].push_back(b);
        lists[b].push_back(a);
    }
    prov.adj_offset.assign(n + 1, 0);
    prov.adj.clear();
    for (size_t i = 0; i < n; ++i) {
        auto& l = lists[i];
        std::sort(l.begin(), l.end());
        l.erase(std::unique(l.begin(), l.end()), l.end());
        prov.adj_offset[i] = static_cast<uint32_t>(prov.adj.size());
        prov.adj.insert(prov.adj.end(), l.begin(), l.end());
    }
    prov.adj_offset[n] = static_cast<uint32_t>(prov.adj.size());
}

int World::province_index(uint32_t external_id) const {
    for (size_t i = 0; i < prov.size(); ++i)
        if (prov.id[i] == external_id) return static_cast<int>(i);
    return -1;
}

std::string World::ruler_title(RealmId r) const {
    const Ruler& k = realm.ruler[r];
    if (k.name.empty()) return "the King of " + realm.name[r];
    if (k.numeral < 1 || k.numeral > 399) return k.name + " " + std::to_string(k.numeral);
    static const char* hundreds[] = {"", "C", "CC", "CCC"};
    static const char* tens[] = {"", "X", "XX", "XXX", "XL", "L", "LX", "LXX", "LXXX", "XC"};
    static const char* ones[] = {"", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX"};
    return k.name + " " + hundreds[k.numeral / 100] + tens[k.numeral / 10 % 10] + ones[k.numeral % 10];
}

int World::culture_index(const std::string& k) const {
    for (size_t i = 0; i < cultures.size(); ++i)
        if (cultures[i].key == k) return static_cast<int>(i);
    return -1;
}

int World::memory_kind_index(const std::string& k) const {
    for (size_t i = 0; i < memory_kinds.size(); ++i)
        if (memory_kinds[i].key == k) return static_cast<int>(i);
    return -1;
}

float World::culture_distance(CultureId a, CultureId b) const {
    if (a == b) return 0.f;
    if (a >= cultures.size() || b >= cultures.size()) return 1.f;
    return cultures[a].family == cultures[b].family ? 0.5f : 1.f;
}

int World::decree_index(const std::string& key) const {
    for (size_t i = 0; i < decrees.size(); ++i)
        if (decrees[i].key == key) return static_cast<int>(i);
    return -1;
}

std::string World::king_of(RealmId r) const {
    return realm.ruler[r].name.empty() ? ruler_title(r) : ruler_title(r) + " of " + realm.name[r];
}

int World::realm_index(const std::string& k) const {
    for (size_t i = 0; i < realm.size(); ++i)
        if (realm.key[i] == k) return static_cast<int>(i);
    return -1;
}

}  // namespace sharrum
