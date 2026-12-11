// CSV loading for game data. Plain text on purpose: modders edit these files directly.
#include <algorithm>
#include <charconv>
#include <cmath>
#include <fstream>
#include <iterator>

#include "parse.h"
#include "sharrum/sim.h"

namespace sharrum {

namespace {

using parse::num;
using parse::split;
using parse::trim;
using Rows = std::vector<std::vector<std::string>>;

// Reads a CSV with a header row. Lines starting with '#' are comments.
bool read_csv(const ReadFile& read, const std::string& name, Rows& rows, std::string& err) {
    std::string text;
    if (!read(name, text)) { err = "cannot open " + name; return false; }
    bool header = true;
    for (std::string line : parse::lines(text)) {
        line = trim(line);
        if (line.empty() || line[0] == '#') continue;
        if (header) { header = false; continue; }
        rows.push_back(parse::split_csv(line));
    }
    return true;
}

int trait_index(const std::string& s) {
    for (int j = 0; j < static_cast<int>(Trait::Count); ++j)
        if (s == kTraitNames[j]) return j;
    return -1;
}

// "food_raw>0.15 & year<=-1200"
std::string parse_conds(const std::string& text, std::vector<EvCond>& out) {
    for (const auto& part : split(text, '&', false)) {
        size_t at = part.find_first_of("<>=");
        if (at == std::string::npos || at == 0) return "bad condition '" + part + "'";
        std::string name = trim(part.substr(0, at));
        char op = part[at];
        size_t vstart = at + 1;
        if ((op == '<' || op == '>') && vstart < part.size() && part[vstart] == '=') { op = op == '<' ? 'l' : 'g'; ++vstart; }
        int v = -1;
        for (int j = 0; j < static_cast<int>(EvVar::Count); ++j)
            if (name == kEvVarNames[j]) v = j;
        if (v < 0) return "unknown condition value '" + name + "'";
        out.push_back({static_cast<EvVar>(v), op, num<float>(part.substr(vstart))});
    }
    return "";
}

// "granary*0.5; unrest+0.1; links-0.4; drought=0.5"
std::string parse_effects(const World& w, const std::string& text, std::vector<EvEffect>& out) {
    for (const auto& part : split(text, ';', false)) {
        size_t at = part.find_first_of("+-*=");
        if (at == std::string::npos || at == 0) return "bad effect '" + part + "'";
        std::string name = trim(part.substr(0, at));
        CultureId culture = kNoCulture;
        int memory = -1;
        if (size_t colon = name.find(':'); colon != std::string::npos) {   // "newcomers:sea_peoples", "memory:gift"
            const std::string arg = trim(name.substr(colon + 1));
            name = trim(name.substr(0, colon));
            if (name == "memory") {
                memory = w.memory_kind_index(arg);
                if (memory < 0) return "effect '" + part + "': unknown memory kind (memories.csv)";
            } else {
                int c = w.culture_index(arg);
                if (c < 0) return "effect '" + part + "': unknown culture";
                culture = static_cast<CultureId>(c);
            }
        }
        int t = -1;
        for (int j = 0; j < static_cast<int>(EvTarget::Count); ++j)
            if (name == kEvTargetNames[j]) t = j;
        if (t < 0) return "unknown effect '" + name + "'";
        const EvTarget target = static_cast<EvTarget>(t);
        char op = part[at];
        float v = num<float>(part.substr(at + 1));
        if (op == '-') { op = '+'; v = -v; }
        const bool people = target == EvTarget::Farmers || target == EvTarget::Staff || target == EvTarget::Artisans;
        if (people && op != '*') return "effect '" + part + "': people change only by '*'";
        if (target == EvTarget::Drought && op != '=') return "effect '" + part + "': drought takes '=' (drought=0.6)";
        if (op == '=' && target != EvTarget::Drought && target != EvTarget::Guard)
            return "effect '" + part + "': use '=' only for drought and guard";
        if (target == EvTarget::Feed && op != '+') return "effect '" + part + "': feed takes '+' (a share of the granary)";
        if ((target == EvTarget::Newcomers) != (culture != kNoCulture))
            return "effect '" + part + "': write newcomers:<culture>+share, and a culture only for newcomers";
        if (target == EvTarget::Newcomers && op != '+') return "effect '" + part + "': newcomers takes '+'";
        if ((target == EvTarget::Memory) != (memory >= 0)) return "effect '" + part + "': write memory:<kind>+value";
        if ((target == EvTarget::SendGrain || target == EvTarget::Memory || target == EvTarget::Pact) && op != '+')
            return "effect '" + part + "': takes + or -";
        out.push_back({target, op, v, culture, static_cast<uint16_t>(memory < 0 ? 0 : memory)});
    }
    return "";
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

// AI weights: "1; proud+1.5; cautious-0.5; granary_months<12?-0.8"
std::string parse_ai(const std::string& text, float& base, std::vector<std::pair<Trait, float>>& traits,
                     std::vector<std::pair<EvCond, float>>& conds) {
    auto parts = split(text, ';', false);
    if (parts.empty()) return "empty ai weight";
    base = num<float>(parts[0]);
    for (size_t i = 1; i < parts.size(); ++i) {
        size_t q = parts[i].find('?');
        if (q != std::string::npos) {
            std::vector<EvCond> cond;
            std::string bad = parse_conds(parts[i].substr(0, q), cond);
            if (!bad.empty() || cond.size() != 1) return "bad ai weight '" + parts[i] + "' " + bad;
            conds.push_back({cond[0], num<float>(parts[i].substr(q + 1))});
            continue;
        }
        size_t at = parts[i].find_first_of("+-");
        int t = at == std::string::npos ? -1 : trait_index(trim(parts[i].substr(0, at)));
        if (t < 0) return "bad ai weight '" + parts[i] + "'";
        traits.push_back({static_cast<Trait>(t), num<float>(parts[i].substr(at))});
    }
    return "";
}

uint64_t fnv1a(const std::string& s) {   // stable across platforms, unlike std::hash
    uint64_t h = 0xCBF29CE484222325ULL;
    for (unsigned char c : s) { h ^= c; h *= 0x100000001B3ULL; }
    return h;
}

static std::string load_world_impl(const ReadFile& read, World& w) {
    std::string err;
    Rows realms, provs, adj, links;
    if (!read_csv(read, "realms.csv", realms, err) || !read_csv(read, "provinces.csv", provs, err) ||
        !read_csv(read, "adjacency.csv", adj, err) || !read_csv(read, "trade_links.csv", links, err))
        return err;

    // cultures.csv (optional): key,name,family,color
    Rows cultures;
    read_csv(read, "cultures.csv", cultures, err);
    for (auto& c : cultures) {
        if (c.size() < 3) return "cultures.csv: expected key,name,family[,color]";
        Culture k{c[0], c[1], c[2]};
        if (c.size() > 3 && !c[3].empty()) {
            const std::string& hex = c[3];
            auto [ptr, ec] = std::from_chars(hex.data(), hex.data() + hex.size(), k.color, 16);
            if (ec != std::errc() || ptr != hex.data() + hex.size()) return "cultures.csv: bad colour '" + hex + "'";
        }
        w.cultures.push_back(k);
    }
    auto culture_of = [&](const std::string& key, CultureId& out) {
        int c = w.culture_index(key);
        if (c < 0) return false;
        out = static_cast<CultureId>(c);
        return true;
    };

    // realms.csv: key,name,capital_id,tin_source,granary,tin,copper,tax_rate,ration[,culture]
    w.realm.resize(realms.size());
    std::vector<uint32_t> capital_ext(realms.size());
    for (size_t i = 0; i < realms.size(); ++i) {
        auto& c = realms[i];
        if (c.size() < 9) return "realms.csv row " + std::to_string(i + 1) + ": expected 9 columns";
        w.realm.key[i] = c[0]; w.realm.name[i] = c[1];
        capital_ext[i] = static_cast<uint32_t>(num<unsigned long>(c[2]));
        w.realm.tin_source[i] = static_cast<uint8_t>(num<int>(c[3]));
        w.realm.granary[i] = num<float>(c[4]); w.realm.tin[i] = num<float>(c[5]);
        w.realm.copper[i] = num<float>(c[6]); w.realm.tax_rate[i] = num<float>(c[7]);
        w.realm.ration[i] = num<float>(c[8]);
        if (c.size() > 9 && !c[9].empty() && !culture_of(c[9], w.realm.culture[i]))
            return "realms.csv: unknown culture '" + c[9] + "' for " + c[0];
    }

    // provinces.csv: id,name,owner,terrain,x,y,farmers,palace_staff,artisans,grain_yield,copper,palace,port
    w.prov.resize(provs.size());
    for (size_t i = 0; i < provs.size(); ++i) {
        auto& c = provs[i];
        if (c.size() < 13) return "provinces.csv row " + std::to_string(i + 1) + ": expected 13 columns";
        w.prov.id[i] = static_cast<uint32_t>(num<unsigned long>(c[0]));
        w.prov.name[i] = c[1];
        int r = w.realm_index(c[2]);
        if (r < 0 && c[2] != "none") return "provinces.csv: unknown realm '" + c[2] + "' for " + c[1];
        w.prov.owner[i] = r < 0 ? kNoRealm : static_cast<RealmId>(r);
        w.prov.terrain[i] = parse_terrain(c[3]);
        w.prov.x[i] = num<float>(c[4]); w.prov.y[i] = num<float>(c[5]);
        w.prov.farmers[i] = num<float>(c[6]); w.prov.palace_staff[i] = num<float>(c[7]);
        w.prov.artisans[i] = num<float>(c[8]); w.prov.grain_yield[i] = num<float>(c[9]);
        w.prov.copper[i] = num<float>(c[10]);
        w.prov.has_palace[i] = static_cast<uint8_t>(num<int>(c[11]));
        w.prov.has_port[i] = static_cast<uint8_t>(num<int>(c[12]));
        if (r >= 0) w.prov.culture[i] = w.realm.culture[r];
        // start with three months of local stores
        w.prov.grain_store[i] = (w.prov.farmers[i] + w.prov.artisans[i]) / 1000.f * 18.f * 3.f;
    }
    for (size_t i = 0; i < realms.size(); ++i) {
        int p = w.province_index(capital_ext[i]);
        if (p < 0) return "realms.csv: capital " + std::to_string(capital_ext[i]) + " not found";
        w.realm.capital[i] = static_cast<ProvinceId>(p);
    }

    // province_cultures.csv (optional): id,culture, where a province differs from its realm or has none
    Rows pcult;
    read_csv(read, "province_cultures.csv", pcult, err);
    for (auto& c : pcult) {
        int p = w.province_index(static_cast<uint32_t>(num<unsigned long>(c.at(0))));
        if (p < 0) return "province_cultures.csv: unknown province " + c[0];
        if (!culture_of(c.at(1), w.prov.culture[p])) return "province_cultures.csv: unknown culture '" + c[1] + "'";
    }

    // adjacency.csv: a,b (province ids)
    std::vector<std::pair<uint32_t, uint32_t>> edges;
    for (auto& c : adj) {
        int a = w.province_index(static_cast<uint32_t>(num<unsigned long>(c.at(0))));
        int b = w.province_index(static_cast<uint32_t>(num<unsigned long>(c.at(1))));
        if (a < 0 || b < 0) return "adjacency.csv: unknown province in " + c[0] + "," + c[1];
        edges.push_back({static_cast<uint32_t>(a), static_cast<uint32_t>(b)});
    }
    w.build_adjacency(edges);

    // trade_links.csv: a,b,capacity (realm keys)
    for (auto& c : links) {
        int a = w.realm_index(c.at(0)), b = w.realm_index(c.at(1));
        if (a < 0 || b < 0) return "trade_links.csv: unknown realm in " + c[0] + "," + c[1];
        w.links.push_back({static_cast<RealmId>(a), static_cast<RealmId>(b), num<float>(c.at(2)), 1.0f});
    }

    // rulers.csv (optional): realm,name,age,traits,name_pool  (traits and names separated by ';')
    Rows rulers;
    read_csv(read, "rulers.csv", rulers, err);   // optional: a missing file leaves rows empty
    for (auto& c : rulers) {
        if (c.size() < 4) return "rulers.csv: expected at least 4 columns for " + (c.empty() ? "a row" : c[0]);
        int r = w.realm_index(c[0]);
        if (r < 0) return "rulers.csv: unknown realm '" + c[0] + "'";
        Ruler k;
        k.name = c[1];
        k.age = num<int>(c[2]);
        auto traits = split(c[3], ';', false);
        if (traits.size() > 2) return "rulers.csv: " + c[0] + " has more than two traits";
        for (size_t i = 0; i < traits.size(); ++i) {
            int t = trait_index(traits[i]);
            if (t < 0) return "rulers.csv: unknown trait '" + traits[i] + "' for " + c[0];
            k.traits[i] = static_cast<Trait>(t);
        }
        if (c.size() > 4) k.name_pool = split(c[4], ';', false);
        // skills: "tablets;messengers;chariots" (0-5), or rolled from his name and traits
        Sim::roll_skills(k, fnv1a(c[0] + "/" + c[1]));
        if (c.size() > 5 && !trim(c[5]).empty()) {
            auto s = split(c[5], ';', false);
            if (s.size() != kPools) return "rulers.csv: " + c[0] + ": skills must be tablets;messengers;chariots";
            for (int i = 0; i < kPools; ++i) k.skill[i] = static_cast<uint8_t>(std::clamp(num<int>(s[i]), 0, kSkillMax));
        }
        k.name_uses.assign(k.name_pool.size(), 0);
        for (size_t i = 0; i < k.name_pool.size(); ++i)
            if (k.name_pool[i] == k.name) k.name_uses[i] = 1;   // the reigning king is "I"
        w.realm.ruler[r] = std::move(k);
    }

    // Diplomacy (all optional). memories.csv: key,name,decay_per_year,inherit
    const size_t nr = w.realm.size();
    w.relation_base.assign(nr * nr, 0.f);
    w.pact.assign(nr * nr, 0);
    Rows mems, rels, letters;
    read_csv(read, "memories.csv", mems, err);
    for (auto& c : mems) {
        if (c.size() < 4) return "memories.csv: expected key,name,decay_per_year,inherit";
        w.memory_kinds.push_back({c[0], c[1], num<float>(c[2]), num<float>(c[3])});
    }
    // relations.csv: a,b,a_of_b,b_of_a,pact (standing opinions c. 1350; pact 1 = sworn brothers)
    read_csv(read, "relations.csv", rels, err);
    for (auto& c : rels) {
        if (c.size() < 4) return "relations.csv: expected a,b,a_of_b,b_of_a[,pact]";
        int a = w.realm_index(c[0]), b = w.realm_index(c[1]);
        if (a < 0 || b < 0) return "relations.csv: unknown realm in " + c[0] + "," + c[1];
        w.relation_base[a * nr + b] = num<float>(c[2]);
        w.relation_base[b * nr + a] = num<float>(c[3]);
        if (c.size() > 4 && num<int>(c[4])) w.pact[a * nr + b] = w.pact[b * nr + a] = 1;
    }
    // letters.csv: key,text (chronicle lines for diplomacy: {from} {to} {from_ruler} {to_ruler} {amount})
    read_csv(read, "letters.csv", letters, err);
    for (auto& c : letters) {
        if (c.size() < 2) return "letters.csv: expected key,text";
        w.letters.push_back({c[0], c[1]});
    }

    // events.csv (optional): id,realms,conditions,chance,cooldown_years,once,effects,title,text
    // event_choices.csv: event,label,effects,ai,result
    Rows events, choices;
    if (read_csv(read, "events.csv", events, err)) {
        if (!read_csv(read, "event_choices.csv", choices, err)) return err;
        for (auto& c : events) {
            if (c.size() < 9) return "events.csv: expected 9 columns for " + (c.empty() ? "a row" : c[0]);
            EventDef e;
            e.id = c[0];
            e.letter = c[1] == "letter";
            for (const auto& k : split(e.letter ? std::string() : c[1], ';', false)) {
                int r = w.realm_index(k);
                if (r < 0) return "events.csv: unknown realm '" + k + "' in " + e.id;
                e.realms.push_back(static_cast<RealmId>(r));
            }
            std::string bad = parse_conds(c[2], e.conds);
            if (bad.empty()) bad = parse_effects(w, c[6], e.effects);
            if (!bad.empty()) return "events.csv: " + e.id + ": " + bad;
            e.chance = num<float>(c[3]);
            e.cooldown_years = num<int>(c[4]);
            e.once = num<int>(c[5]) != 0;
            e.title = c[7]; e.text = c[8];
            w.event_defs.push_back(std::move(e));
        }
        for (auto& c : choices) {
            if (c.size() < 5) return "event_choices.csv: expected 5 columns for " + (c.empty() ? "a row" : c[0]);
            EventDef* e = nullptr;
            for (auto& d : w.event_defs) if (d.id == c[0]) e = &d;
            if (!e) return "event_choices.csv: unknown event '" + c[0] + "'";
            EventChoice ch;
            ch.label = c[1];
            std::string bad = parse_effects(w, c[2], ch.effects);
            if (!bad.empty()) return "event_choices.csv: " + c[0] + ": " + bad;
            bad = parse_ai(c[3], ch.ai_base, ch.ai_traits, ch.ai_conds);
            if (!bad.empty()) return "event_choices.csv: " + c[0] + ": " + bad;
            ch.result = c[4];
            e->choices.push_back(std::move(ch));
        }
    }
    // decrees.csv (optional): key,pool,cost,target,conditions,effects,ai,name,text,desc
    Rows decrees;
    if (read_csv(read, "decrees.csv", decrees, err)) {
        for (auto& c : decrees) {
            if (c.size() < 10) return "decrees.csv: expected 10 columns for " + (c.empty() ? "a row" : c[0]);
            DecreeDef d;
            d.key = c[0];
            int pool = -1;
            for (int i = 0; i < kPools; ++i) if (c[1] == kPoolNames[i]) pool = i;
            if (pool < 0) return "decrees.csv: " + d.key + ": unknown pool '" + c[1] + "'";
            d.pool = static_cast<Pool>(pool);
            d.cost = num<float>(c[2]);
            if (c[3] != "self" && c[3] != "realm") return "decrees.csv: " + d.key + ": target must be self or realm";
            d.needs_other = c[3] == "realm";
            std::string bad = parse_conds(c[4], d.conds);
            if (bad.empty()) bad = parse_effects(w, c[5], d.effects);
            if (bad.empty()) bad = parse_ai(c[6], d.ai_base, d.ai_traits, d.ai_conds);
            if (!bad.empty()) return "decrees.csv: " + d.key + ": " + bad;
            d.name = c[7]; d.text = c[8]; d.desc = c[9];
            w.decrees.push_back(std::move(d));
        }
    }
    err.clear();
    w.event_last_year.assign(w.event_defs.size() * w.realm.size(), World::kNever);
    return "";
}

ReadFile read_from_dir(const std::string& dir) {
    return [dir](const std::string& name, std::string& contents) {
        std::ifstream f(dir + "/" + name, std::ios::binary);
        if (!f) return false;
        contents.assign(std::istreambuf_iterator<char>(f), std::istreambuf_iterator<char>());
        return true;
    };
}

std::string load_world(const std::string& dir, World& w) { return load_world(read_from_dir(dir), w); }

std::string load_world(const ReadFile& read, World& w) {
    try {
        return load_world_impl(read, w);
    } catch (const std::exception& e) {   // a malformed number in a data file
        return std::string("data error: ") + e.what();
    }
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
