// CSV loading for game data. Plain text on purpose: modders edit these files directly.
#include <cmath>
#include <fstream>
#include <sstream>

#include "sharrum/sim.h"

namespace sharrum {

namespace {

using Rows = std::vector<std::vector<std::string>>;

std::string trim(const std::string& s) {
    size_t a = s.find_first_not_of(" \t\r\n"), b = s.find_last_not_of(" \t\r\n");
    return a == std::string::npos ? "" : s.substr(a, b - a + 1);
}

// Reads a CSV with a header row. Lines starting with '#' are comments.
bool read_csv(const std::string& path, Rows& rows, std::string& err) {
    std::ifstream f(path);
    if (!f) { err = "cannot open " + path; return false; }
    std::string line;
    bool header = true;
    while (std::getline(f, line)) {
        line = trim(line);
        if (line.empty() || line[0] == '#') continue;
        if (header) { header = false; continue; }
        std::vector<std::string> cols;
        std::stringstream ss(line);
        std::string c;
        while (std::getline(ss, c, ',')) cols.push_back(trim(c));
        rows.push_back(cols);
    }
    return true;
}

std::vector<std::string> split(const std::string& s, char sep) {
    std::vector<std::string> out;
    std::stringstream ss(s);
    std::string part;
    while (std::getline(ss, part, sep))
        if (!trim(part).empty()) out.push_back(trim(part));
    return out;
}

Terrain parse_terrain(const std::string& s) {
    if (s == "hills") return Terrain::Hills;
    if (s == "mountains") return Terrain::Mountains;
    if (s == "desert") return Terrain::Desert;
    if (s == "river") return Terrain::River;
    if (s == "coastal") return Terrain::Coastal;
    if (s == "marsh") return Terrain::Marsh;
    return Terrain::Plains;
}

}  // namespace

std::string load_world(const std::string& dir, World& w) {
    std::string err;
    Rows realms, provs, adj, links;
    if (!read_csv(dir + "/realms.csv", realms, err) || !read_csv(dir + "/provinces.csv", provs, err) ||
        !read_csv(dir + "/adjacency.csv", adj, err) || !read_csv(dir + "/trade_links.csv", links, err))
        return err;

    // realms.csv: key,name,capital_id,tin_source,granary,tin,copper,tax_rate,ration
    w.realm.resize(realms.size());
    std::vector<uint32_t> capital_ext(realms.size());
    for (size_t i = 0; i < realms.size(); ++i) {
        auto& c = realms[i];
        if (c.size() < 9) return "realms.csv row " + std::to_string(i + 1) + ": expected 9 columns";
        w.realm.key[i] = c[0]; w.realm.name[i] = c[1];
        capital_ext[i] = static_cast<uint32_t>(std::stoul(c[2]));
        w.realm.tin_source[i] = static_cast<uint8_t>(std::stoi(c[3]));
        w.realm.granary[i] = std::stof(c[4]); w.realm.tin[i] = std::stof(c[5]);
        w.realm.copper[i] = std::stof(c[6]); w.realm.tax_rate[i] = std::stof(c[7]);
        w.realm.ration[i] = std::stof(c[8]);
    }

    // provinces.csv: id,name,owner,terrain,x,y,farmers,palace_staff,artisans,grain_yield,copper,palace,port
    w.prov.resize(provs.size());
    for (size_t i = 0; i < provs.size(); ++i) {
        auto& c = provs[i];
        if (c.size() < 13) return "provinces.csv row " + std::to_string(i + 1) + ": expected 13 columns";
        w.prov.id[i] = static_cast<uint32_t>(std::stoul(c[0]));
        w.prov.name[i] = c[1];
        int r = w.realm_index(c[2]);
        if (r < 0 && c[2] != "none") return "provinces.csv: unknown realm '" + c[2] + "' for " + c[1];
        w.prov.owner[i] = r < 0 ? kNoRealm : static_cast<RealmId>(r);
        w.prov.terrain[i] = parse_terrain(c[3]);
        w.prov.x[i] = std::stof(c[4]); w.prov.y[i] = std::stof(c[5]);
        w.prov.farmers[i] = std::stof(c[6]); w.prov.palace_staff[i] = std::stof(c[7]);
        w.prov.artisans[i] = std::stof(c[8]); w.prov.grain_yield[i] = std::stof(c[9]);
        w.prov.copper[i] = std::stof(c[10]);
        w.prov.has_palace[i] = static_cast<uint8_t>(std::stoi(c[11]));
        w.prov.has_port[i] = static_cast<uint8_t>(std::stoi(c[12]));
        // start with three months of local stores
        w.prov.grain_store[i] = (w.prov.farmers[i] + w.prov.artisans[i]) / 1000.f * 18.f * 3.f;
    }
    for (size_t i = 0; i < realms.size(); ++i) {
        int p = w.province_index(capital_ext[i]);
        if (p < 0) return "realms.csv: capital " + std::to_string(capital_ext[i]) + " not found";
        w.realm.capital[i] = static_cast<ProvinceId>(p);
    }

    // adjacency.csv: a,b (province ids)
    std::vector<std::pair<uint32_t, uint32_t>> edges;
    for (auto& c : adj) {
        int a = w.province_index(static_cast<uint32_t>(std::stoul(c.at(0))));
        int b = w.province_index(static_cast<uint32_t>(std::stoul(c.at(1))));
        if (a < 0 || b < 0) return "adjacency.csv: unknown province in " + c[0] + "," + c[1];
        edges.push_back({static_cast<uint32_t>(a), static_cast<uint32_t>(b)});
    }
    w.build_adjacency(edges);

    // trade_links.csv: a,b,capacity (realm keys)
    for (auto& c : links) {
        int a = w.realm_index(c.at(0)), b = w.realm_index(c.at(1));
        if (a < 0 || b < 0) return "trade_links.csv: unknown realm in " + c[0] + "," + c[1];
        w.links.push_back({static_cast<RealmId>(a), static_cast<RealmId>(b), std::stof(c.at(2)), 1.0f});
    }

    // rulers.csv (optional): realm,name,age,traits,name_pool  (traits and names separated by ';')
    Rows rulers;
    if (std::ifstream(dir + "/rulers.csv") && !read_csv(dir + "/rulers.csv", rulers, err)) return err;
    for (auto& c : rulers) {
        if (c.size() < 4) return "rulers.csv: expected at least 4 columns for " + (c.empty() ? "a row" : c[0]);
        int r = w.realm_index(c[0]);
        if (r < 0) return "rulers.csv: unknown realm '" + c[0] + "'";
        Ruler k;
        k.name = c[1];
        k.age = std::stoi(c[2]);
        auto traits = split(c[3], ';');
        if (traits.size() > 2) return "rulers.csv: " + c[0] + " has more than two traits";
        for (size_t i = 0; i < traits.size(); ++i) {
            int t = -1;
            for (int j = 0; j < static_cast<int>(Trait::Count); ++j)
                if (traits[i] == kTraitNames[j]) t = j;
            if (t < 0) return "rulers.csv: unknown trait '" + traits[i] + "' for " + c[0];
            k.traits[i] = static_cast<Trait>(t);
        }
        if (c.size() > 4) k.name_pool = split(c[4], ';');
        k.name_uses.assign(k.name_pool.size(), 0);
        for (size_t i = 0; i < k.name_pool.size(); ++i)
            if (k.name_pool[i] == k.name) k.name_uses[i] = 1;   // the reigning king is "I"
        w.realm.ruler[r] = std::move(k);
    }
    return "";
}

World make_synthetic_world(int n, int realms, uint64_t seed) {
    World w;
    w.rng_state = seed ? seed : 1;
    auto rnd = [&]() {
        uint64_t x = w.rng_state;
        x ^= x >> 12; x ^= x << 25; x ^= x >> 27;
        w.rng_state = x;
        return static_cast<float>((x * 0x2545F4914F6CDD1DULL) >> 40) / static_cast<float>(1ULL << 24);
    };
    int side = static_cast<int>(std::ceil(std::sqrt(static_cast<double>(n))));
    w.prov.resize(n);
    w.realm.resize(realms);
    std::vector<float> cx(realms), cy(realms);
    for (int r = 0; r < realms; ++r) {
        cx[r] = rnd() * side; cy[r] = rnd() * side;
        w.realm.key[r] = "realm_" + std::to_string(r);
        w.realm.name[r] = w.realm.key[r];
        w.realm.tin_source[r] = r < 3;
        w.realm.granary[r] = 500.f; w.realm.tin[r] = 5.f; w.realm.copper[r] = 30.f;
        w.realm.tax_rate[r] = 0.2f; w.realm.ration[r] = 18.f;
    }
    std::vector<std::pair<uint32_t, uint32_t>> edges;
    for (int i = 0; i < n; ++i) {
        int gx = i % side, gy = i / side;
        w.prov.id[i] = i; w.prov.name[i] = "p" + std::to_string(i);
        w.prov.x[i] = 19.f + gx * 31.f / side; w.prov.y[i] = 25.f + gy * 18.f / side;
        int best = 0; float bd = 1e30f;
        for (int r = 0; r < realms; ++r) {
            float d = (gx - cx[r]) * (gx - cx[r]) + (gy - cy[r]) * (gy - cy[r]);
            if (d < bd) { bd = d; best = r; }
        }
        w.prov.owner[i] = static_cast<RealmId>(best);
        w.prov.terrain[i] = static_cast<Terrain>(static_cast<int>(rnd() * 7) % 7);
        w.prov.farmers[i] = 2000.f + rnd() * 8000.f;
        w.prov.palace_staff[i] = rnd() < 0.1f ? 800.f : 0.f;
        w.prov.artisans[i] = 100.f + rnd() * 400.f;
        w.prov.grain_yield[i] = 22.f + rnd() * 10.f;
        w.prov.copper[i] = rnd() < 0.05f ? 3.f : 0.f;
        w.prov.grain_store[i] = (w.prov.farmers[i] + w.prov.artisans[i]) / 1000.f * 18.f * 3.f;
        if (gx + 1 < side && i + 1 < n) edges.push_back({(uint32_t)i, (uint32_t)(i + 1)});
        if (i + side < n) edges.push_back({(uint32_t)i, (uint32_t)(i + side)});
    }
    for (int r = 0; r < realms; ++r) w.realm.capital[r] = 0;
    w.build_adjacency(edges);
    // trade links between realms whose provinces touch
    std::vector<std::vector<uint8_t>> linked(realms, std::vector<uint8_t>(realms, 0));
    for (auto [a, b] : edges) {
        RealmId ra = w.prov.owner[a], rb = w.prov.owner[b];
        if (ra != rb && !linked[ra][rb]) {
            linked[ra][rb] = linked[rb][ra] = 1;
            w.links.push_back({ra, rb, 20.f, 1.f});
        }
    }
    return w;
}

}  // namespace sharrum
