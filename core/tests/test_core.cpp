// Core tests: run with `ctest` or
//   ./sharrum_tests <game/data dir> <tests/fixtures/provinces.rle>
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
        auto people = [&] { float a = 0; for (size_t p = 0; p < w.prov.size(); ++p) a += w.prov.farmers[p]; return a; };
        float strain_1300 = 0, pop_1250 = 0, peak = 0, pop_low = 1e30f, strain_900 = 0;
        while (w.cal.year < -900) {
            s.run_days(360);
            int y = -w.cal.year;
            if (y == 1300) strain_1300 = avg();
            if (y == 1250) pop_1250 = people();
            if (y <= 1190 && y >= 1080) { for (float v : w.realm.strain) peak = std::max(peak, v); pop_low = std::min(pop_low, people()); }
        }
        strain_900 = avg();
        std::printf("      avg Strain 1300 BCE %.1f; worst Strain 1190-1080 %.1f; people at low %.0f%% of 1250; avg Strain 900 BCE %.1f\n",
                    strain_1300, peak, 100.f * pop_low / pop_1250, strain_900);
        CHECK(strain_1300 < 10.f, "golden age: average Strain stays low in 1300 BCE");
        CHECK(peak > 50.f, "collapse: some realm passes 50 Strain during the dry period");
        CHECK(pop_low < 0.8f * pop_1250, "collapse: population falls by over a fifth");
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
