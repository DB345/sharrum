// Sharrum simulation core — world state.
// Data-oriented layout: every province/realm field is its own flat array
// ("structure of arrays") so monthly passes over 2,000+ provinces stay cache-friendly.
#pragma once
#include <cstdint>
#include <string>
#include <vector>

namespace sharrum {

using ProvinceId = uint32_t;
using RealmId = uint16_t;
constexpr RealmId kNoRealm = 0xFFFF;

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
    // per-month diagnostics, rebuilt each tick
    std::vector<float> food_shortfall;  // 0..1
    std::vector<float> bronze_shortfall;// 0..1
    std::vector<float> ration_shortfall;// 0..1
    std::vector<float> trade_disruption;// 0..1
    std::vector<float> avg_unrest;      // 0..1
    std::vector<float> decline;         // 0..1, population lost since the start
    std::vector<float> base_pop;        // farmers + artisans at the start
    std::vector<float> strain;          // 0..100, the collapse meter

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

struct Calendar {
    int year = -1350;   // negative = BCE
    int day = 0;        // 0..359 (schematic 12 x 30 day calendar)
    int month() const { return day / 30; }
};

struct World {
    Provinces prov;
    Realms realm;
    std::vector<TradeLink> links;
    std::vector<DroughtCell> droughts;
    Calendar cal;
    uint64_t rng_state = 0x5A2E1350ULL;  // deterministic: same seed = same history

    void build_adjacency(const std::vector<std::pair<uint32_t, uint32_t>>& edges);
    int province_index(uint32_t external_id) const;
    int realm_index(const std::string& key) const;
};

}  // namespace sharrum
