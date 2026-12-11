// The king's points (tablets, messengers, chariots) and the decrees he spends them on.
#include <algorithm>

#include "sharrum/sim.h"

namespace sharrum {

void Sim::roll_skills(Ruler& k, uint64_t h) {
    // splitmix64, then 2 bits per skill (0..3), nudged by his traits
    h += 0x9E3779B97F4A7C15ULL;
    h = (h ^ (h >> 30)) * 0xBF58476D1CE4E5B9ULL;
    h = (h ^ (h >> 27)) * 0x94D049BB133111EBULL;
    h ^= h >> 31;
    int s[kPools];
    for (int i = 0; i < kPools; ++i) s[i] = static_cast<int>((h >> (8 * i)) & 3u);
    auto nudge = [&](Trait t, Pool p, int by) { if (k.has(t)) s[static_cast<int>(p)] += by; };
    nudge(Trait::Builder, Pool::Tablets, 2);
    nudge(Trait::Cautious, Pool::Tablets, 1);
    nudge(Trait::Generous, Pool::Messengers, 2);
    nudge(Trait::Pious, Pool::Messengers, 1);
    nudge(Trait::Paranoid, Pool::Messengers, -1);
    nudge(Trait::Proud, Pool::Messengers, -1);
    nudge(Trait::Ambitious, Pool::Chariots, 2);
    nudge(Trait::Paranoid, Pool::Chariots, 1);
    for (int i = 0; i < kPools; ++i) k.skill[i] = static_cast<uint8_t>(std::clamp(s[i], 0, kSkillMax));
}

float Sim::points_gain(RealmId r, Pool pool) const {
    return t_.points_base + w_.realm.ruler[r].skill[static_cast<int>(pool)];
}

void Sim::points_pass() {
    auto& R = w_.realm;
    for (size_t ri = 0; ri < R.size(); ++ri) {
        const RealmId r = static_cast<RealmId>(ri);
        for (int i = 0; i < kPools; ++i)
            R.points[r][i] = std::min(t_.points_cap, R.points[r][i] + points_gain(r, static_cast<Pool>(i)));
        if (R.guard[r] > 0) --R.guard[r];
    }
}

bool Sim::spend(RealmId r, Pool pool, float cost) {
    if (r >= w_.realm.size()) return false;
    float& pts = w_.realm.points[r][static_cast<int>(pool)];
    if (pts < cost) return false;
    pts -= cost;
    return true;
}

bool Sim::can_enact(RealmId r, size_t d, RealmId other) const {
    if (r >= w_.realm.size() || d >= w_.decrees.size()) return false;
    const DecreeDef& e = w_.decrees[d];
    if (e.needs_other && (other >= w_.realm.size() || other == r)) return false;
    if (w_.realm.points[r][static_cast<int>(e.pool)] < e.cost) return false;
    for (const auto& c : e.conds)
        if (!condition_holds(c, r, other)) return false;
    return true;
}

bool Sim::enact(RealmId r, const std::string& key, RealmId other) {
    const int d = w_.decree_index(key);
    if (d < 0 || !can_enact(r, static_cast<size_t>(d), other)) return false;
    const DecreeDef& e = w_.decrees[static_cast<size_t>(d)];
    if (!e.needs_other) other = kNoRealm;
    spend(r, e.pool, e.cost);
    apply(e.effects, r, other);
    std::string line = fill(e.text.empty() ? e.name : e.text, r, other);
    if (!line.empty() && line[0] >= 'a' && line[0] <= 'z') line[0] = static_cast<char>(line[0] - 'a' + 'A');
    note(EventKind::Decree, r, std::move(line));
    w_.events.back().other = other;
    return true;
}

float Sim::ai_weight(float base, const std::vector<std::pair<Trait, float>>& traits,
                     const std::vector<std::pair<EvCond, float>>& conds, RealmId r, RealmId other) const {
    const Ruler& k = w_.realm.ruler[r];
    float v = base;
    for (auto [trait, mod] : traits)
        if (k.has(trait)) v += mod;
    for (const auto& [cond, mod] : conds)
        if (condition_holds(cond, r, other)) v += mod;
    return v;
}

// Each AI king enacts at most one decree a month: the one he wants most, if he wants it enough (weight 1).
// No RNG: the same state gives the same decree.
void Sim::decree_pass() {
    auto& R = w_.realm;
    const size_t n = R.size();
    for (size_t ri = 0; ri < n; ++ri) {
        const RealmId r = static_cast<RealmId>(ri);
        if (R.player[r]) continue;
        int best = -1;
        RealmId best_other = kNoRealm;
        float best_w = 1.f;
        for (size_t d = 0; d < w_.decrees.size(); ++d) {
            const DecreeDef& e = w_.decrees[d];
            RealmId other = kNoRealm;
            if (e.needs_other) {   // an envoy goes to the friend he is not yet sworn to
                float o_best = -1e9f;
                for (size_t b = 0; b < n; ++b) {
                    const RealmId bb = static_cast<RealmId>(b);
                    if (bb == r || w_.has_pact(r, bb)) continue;
                    const float o = opinion(r, bb);
                    if (o > o_best) { o_best = o; other = bb; }
                }
                if (other == kNoRealm) continue;
            }
            if (!can_enact(r, d, other)) continue;
            if (e.pool == Pool::Messengers && R.points[r][1] - e.cost < t_.decree_ai_reserve) continue;
            const float wgt = ai_weight(e.ai_base, e.ai_traits, e.ai_conds, r, other);
            if (wgt >= best_w) { best_w = wgt; best = static_cast<int>(d); best_other = other; }
        }
        if (best >= 0) enact(r, w_.decrees[static_cast<size_t>(best)].key, best_other);
    }
}

bool Sim::court_gift(RealmId from, RealmId to, float tonnes) {
    if (from >= w_.realm.size() || to >= w_.realm.size() || from == to || !spend(from, Pool::Messengers, t_.gift_cost))
        return false;
    send_gift(from, to, tonnes);
    return true;
}

bool Sim::court_grain(RealmId from, RealmId to, float tonnes) {
    if (from >= w_.realm.size() || to >= w_.realm.size() || from == to || !spend(from, Pool::Messengers, t_.grain_cost))
        return false;
    send_grain(from, to, tonnes);
    return true;
}

bool Sim::court_pact(RealmId from, RealmId to) {
    if (from >= w_.realm.size() || to >= w_.realm.size() || from == to || w_.has_pact(from, to) ||
        !spend(from, Pool::Messengers, t_.pact_cost))
        return false;
    return propose_pact(from, to);
}

}  // namespace sharrum
