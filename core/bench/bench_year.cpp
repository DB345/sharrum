// Performance budget check: one game year must simulate in under 60 seconds at top speed.
// Usage: ./sharrum_bench [provinces=2500] [realms=60] [years=10]
#include <chrono>
#include <cstdio>
#include <cstdlib>

#include "sharrum/sim.h"

using namespace sharrum;

int main(int argc, char** argv) {
    int n = argc > 1 ? std::atoi(argv[1]) : 2500;
    int realms = argc > 2 ? std::atoi(argv[2]) : 60;
    int years = argc > 3 ? std::atoi(argv[3]) : 10;

    World w = make_synthetic_world(n, realms, 1350);
    Sim sim(w);
    auto t0 = std::chrono::steady_clock::now();
    sim.run_days(360 * years);
    auto t1 = std::chrono::steady_clock::now();
    double ms = std::chrono::duration<double, std::milli>(t1 - t0).count();

    float max_strain = 0, avg_strain = 0;
    for (size_t r = 0; r < w.realm.size(); ++r) {
        max_strain = w.realm.strain[r] > max_strain ? w.realm.strain[r] : max_strain;
        avg_strain += w.realm.strain[r];
    }
    avg_strain /= static_cast<float>(w.realm.size());

    std::printf("%d provinces, %d realms, %d years simulated in %.1f ms (%.2f ms per game year)\n",
                n, realms, years, ms, ms / years);
    std::printf("budget: 60,000 ms per game year -> %s (%.0fx headroom)\n",
                ms / years < 60000.0 ? "PASS" : "FAIL", 60000.0 / (ms / years));
    std::printf("end state: avg Strain %.1f, max Strain %.1f, %zu active droughts\n",
                avg_strain, max_strain, w.droughts.size());
    return 0;
}
