// Sharrum simulation core — systems and the tick loop.
#pragma once
#include <string>
#include "sharrum/world.h"

namespace sharrum {

// Tunables, kept in one place so the balancing spreadsheet can drive them later.
struct Tuning {
    float ration_per_1000_pop = 18.0f;     // tonnes of grain eaten per 1,000 people per month
    float bronze_need_per_1000_artisans = 2.0f;
    float tin_to_bronze = 0.10f;           // ~1 part tin to 9 parts copper
    float tin_income_per_source = 6.0f;    // tonnes of tin entering each tin-road realm per month
    float unrest_from_hunger = 0.25f;      // added per month at total shortfall
    float unrest_decay = 0.04f;
    float flee_rate = 0.03f;               // share of hungry farmers who leave per month
    float famine_rate = 0.02f;             // share of hungry people who die per month
    float growth_rate = 0.0008f;           // monthly growth while stores hold 2+ months (~1% a year)
    float resettle_rate = 0.0004f;         // settlers per month as a share of land capacity
    float land_cap_mult = 1.3f;            // land capacity = starting farmers x this
    float over_cap_yield = 0.3f;           // yield of each farmer beyond capacity
    float spoil_local = 0.02f;             // village stores lost per month
    float spoil_granary = 0.03f;           // palace granary lost per month
    float relief_rate = 0.15f;             // share of the granary a palace can send out per month
    float relief_reserve = 0.25f;          // years of staff rations the palace keeps back
    float link_recovery = 0.03f;           // trade link health regained per month
    float drought_chance_per_month = 0.02f;
    float aridity_peak = 0.25f;            // harvest loss at the height of the Late Bronze Age dry period
    float strain_w_food = 30, strain_w_bronze = 10, strain_w_ration = 15,
          strain_w_trade = 10, strain_w_unrest = 15, strain_w_decline = 20;
    float collapse_threshold = 70.0f;      // Strain above this starts collapse events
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

    const World& world() const { return w_; }
    const Tuning& tuning() const { return t_; }

private:
    void climate_pass();
    void harvest_pass();
    void palace_pass();
    void trade_pass();
    void bronze_pass();
    void unrest_and_migration_pass();
    void strain_pass();
    float rand01();

    World& w_;
    Tuning t_;
};

// Loads a world from CSV files in `dir` (realms.csv, provinces.csv, adjacency.csv, trade_links.csv).
// Returns an empty string on success, or an error message.
std::string load_world(const std::string& dir, World& out);

// Builds a synthetic world for performance tests: a grid of `n` provinces split among `realms` realms.
World make_synthetic_world(int n, int realms, uint64_t seed);

}  // namespace sharrum
