// Diplomacy: opinions built from standing relations, shared language, traits and a ledger of memories;
// AI kings send gifts, ask for grain in famine, swear treaties of brotherhood and break them.
// Letters to the player go through the event system (events.csv rows with realms = "letter").
#include <algorithm>

#include "sharrum/sim.h"

namespace sharrum {

float Sim::opinion(RealmId a, RealmId b) const {
    const auto& R = w_.realm;
    if (a == b) return 100.f;
    const size_t n = R.size();
    float v = w_.relation_base.size() == n * n ? w_.relation_base[a * n + b] : 0.f;
    for (const auto& m : w_.memories)
        if (m.holder == a && m.about == b) v += m.value;
    if (w_.has_pact(a, b)) v += t_.pact_opinion;
    const float d = w_.culture_distance(R.culture[a], R.culture[b]);
    if (R.culture[a] != kNoCulture) v += d == 0.f ? t_.same_culture_opinion : (d < 1.f ? t_.related_culture_opinion : 0.f);
    const Ruler& k = R.ruler[a];
    if (k.has(Trait::Paranoid)) v += t_.paranoid_opinion;
    if (k.has(Trait::Generous)) v += t_.generous_opinion;
    return std::clamp(v, -100.f, 100.f);
}

void Sim::add_memory(RealmId holder, RealmId about, uint16_t kind, float value) {
    if (holder == about || kind >= w_.memory_kinds.size()) return;
    for (auto& m : w_.memories)
        if (m.holder == holder && m.about == about && m.kind == kind) { m.value += value; return; }
    w_.memories.push_back({holder, about, kind, value});
}

void Sim::letter(const std::string& key, RealmId from, RealmId to, float amount) {
    std::string text;
    for (const auto& [k, t] : w_.letters)
        if (k == key) text = t;
    if (text.empty()) return;
    std::string out;
    for (size_t i = 0; i < text.size();) {
        auto take = [&](const char* tag, const std::string& with) {
            const size_t len = std::char_traits<char>::length(tag);
            if (text.compare(i, len, tag) != 0) return false;
            out += with; i += len;
            return true;
        };
        if (take("{from_king}", w_.king_of(from)) || take("{to_king}", w_.king_of(to)) ||
            take("{from_ruler}", w_.ruler_title(from)) || take("{to_ruler}", w_.ruler_title(to)) ||
            take("{from}", w_.realm.name[from]) || take("{to}", w_.realm.name[to]) ||
            take("{amount}", std::to_string(static_cast<int>(amount + 0.5f))) ||
            take("{talents}", std::to_string(static_cast<int>(amount * t_.talents_per_tonne + 0.5f))))
            continue;
        out += text[i++];
    }
    note(EventKind::Letter, from, std::move(out));
    w_.events.back().other = to;
}

void Sim::send_grain(RealmId from, RealmId to, float tonnes) {
    auto& R = w_.realm;
    if (from >= R.size() || to >= R.size() || from == to) return;
    tonnes = std::clamp(tonnes, 0.f, R.granary[from]);
    if (tonnes <= 0.f) return;
    R.granary[from] -= tonnes;
    R.granary[to] += tonnes;
    const bool hungry = R.food_raw[to] > t_.aid_ask_food_raw * 0.5f;   // grain in a famine is remembered for long
    const int k = w_.memory_kind_index(hungry ? "grain_aid" : "gift");
    if (k >= 0) add_memory(to, from, static_cast<uint16_t>(k), hungry ? t_.grain_aid_opinion : t_.gift_opinion);
    letter(hungry ? "grain_aid" : "grain_gift", from, to, tonnes);
}

void Sim::send_gift(RealmId from, RealmId to, float tonnes) {
    auto& R = w_.realm;
    if (from >= R.size() || to >= R.size() || from == to) return;
    const float before = R.copper[from];
    tonnes = std::clamp(tonnes, 0.f, before);
    if (tonnes <= 0.f) return;
    R.copper[from] -= tonnes;
    R.copper[to] += tonnes;
    const float share = before > 0.f ? tonnes / before : 0.f;
    const bool insult = R.ruler[to].has(Trait::Proud) && share < t_.gift_insults_below;
    const int k = w_.memory_kind_index(insult ? "insult" : "gift");
    if (k >= 0)
        add_memory(to, from, static_cast<uint16_t>(k),
                   insult ? t_.insult_opinion : (share >= t_.gift_share_generous ? t_.gift_opinion_lavish : t_.gift_opinion));
    letter(insult ? "insulting_gift" : "gift", from, to, tonnes);
}

void Sim::set_pact(RealmId a, RealmId b, bool on) {
    const size_t n = w_.realm.size();
    if (a >= n || b >= n || a == b || w_.pact.size() != n * n) return;
    w_.pact[a * n + b] = w_.pact[b * n + a] = on ? 1 : 0;
}

bool Sim::propose_pact(RealmId from, RealmId to) {
    if (from >= w_.realm.size() || to >= w_.realm.size() || from == to) return false;
    if (w_.has_pact(from, to)) return true;
    if (opinion(to, from) > t_.pact_accept_at) {
        set_pact(from, to, true);
        letter("pact", from, to, 0.f);
        return true;
    }
    const int k = w_.memory_kind_index("pact_refused");
    if (k >= 0) add_memory(from, to, static_cast<uint16_t>(k), -8.f);
    letter("pact_refused", to, from, 0.f);
    return false;
}

void Sim::break_pact(RealmId from, RealmId to) {
    if (!w_.has_pact(from, to)) return;
    set_pact(from, to, false);
    const int k = w_.memory_kind_index("oath_broken");
    if (k >= 0) add_memory(to, from, static_cast<uint16_t>(k), -40.f);
    letter("pact_broken", from, to, 0.f);
}

// RNG (event stream) order: per AI realm in index order, one gift roll in the first month of the year when its
// granary is full; aid letters and the answers to them roll as events do.
void Sim::diplomacy_pass() {
    auto& R = w_.realm;
    const size_t n = R.size();
    if (w_.cal.day == 0) {   // memories fade once a year
        for (auto& m : w_.memories) m.value *= 1.f - w_.memory_kinds[m.kind].decay;
        w_.memories.erase(std::remove_if(w_.memories.begin(), w_.memories.end(),
                                         [](const Memory& m) { return m.value > -1.f && m.value < 1.f; }),
                          w_.memories.end());
    }
    const int month = w_.cal.month();
    if (month % 3 != 0) return;
    auto months_in_store = [&](RealmId r) { return event_var(EvVar::GranaryMonths, r, kNoRealm); };
    auto linked = [&](RealmId a, RealmId b) {
        for (const auto& l : w_.links)
            if ((l.a == a && l.b == b) || (l.a == b && l.b == a)) return true;
        return false;
    };

    for (size_t ri = 0; ri < n; ++ri) {
        const RealmId r = static_cast<RealmId>(ri);
        if (R.player[r]) continue;
        const Ruler& k = R.ruler[r];

        // A hungry king writes to the friend most likely to send grain.
        if (R.food_raw[r] > t_.aid_ask_food_raw && months_in_store(r) < t_.aid_ask_granary_months &&
            w_.cal.year - last_aid_ask_[r] >= t_.aid_ask_cooldown_years) {
            int best = -1;
            float best_score = -1e9f;
            for (size_t b = 0; b < n; ++b) {
                const RealmId bb = static_cast<RealmId>(b);
                if (bb == r || months_in_store(bb) < t_.aid_giver_min_months) continue;
                const float o = opinion(bb, r);
                if (o < t_.aid_ask_min_opinion) continue;
                const float score = o + (w_.has_pact(r, bb) ? 30.f : 0.f);
                if (score > best_score) { best_score = score; best = static_cast<int>(b); }
            }
            if (best >= 0) {
                last_aid_ask_[r] = w_.cal.year;
                fire_letter("aid_request", static_cast<RealmId>(best), r);
            }
        }

        if (month != 0) continue;

        // Greeting gifts: the brotherhood of kings.
        if (months_in_store(r) > t_.gift_min_granary_months && R.copper[r] > 0.f) {
            float chance = t_.gift_chance * (k.has(Trait::Generous) ? 2.f : 1.f) * (k.has(Trait::Paranoid) ? 0.5f : 1.f);
            if (rand01(w_.rng_events) < chance && R.points[r][static_cast<int>(Pool::Messengers)] >= t_.gift_cost) {
                int target = -1;
                float best = 0.f;
                for (size_t b = 0; b < n; ++b) {
                    const RealmId bb = static_cast<RealmId>(b);
                    if (bb == r || !(linked(r, bb) || w_.has_pact(r, bb))) continue;
                    const float o = opinion(r, bb);
                    if (o > best) { best = o; target = static_cast<int>(b); }
                }
                if (target >= 0 && spend(r, Pool::Messengers, t_.gift_cost)) {
                    const bool stingy = (k.has(Trait::Ambitious) || k.has(Trait::Paranoid)) &&
                                        !R.ruler[target].has(Trait::Proud);   // even a miser knows a proud king counts
                    const float share = k.has(Trait::Generous) ? t_.gift_share_generous
                                        : stingy ? t_.gift_share_stingy : t_.gift_share;
                    send_gift(r, static_cast<RealmId>(target), R.copper[r] * share);
                }
            }
        }

        // Treaties: break one with a realm now hated (pious kings keep their oaths longer), or offer one.
        for (size_t b = 0; b < n; ++b) {
            const RealmId bb = static_cast<RealmId>(b);
            if (bb != r && w_.has_pact(r, bb) &&
                opinion(r, bb) < (k.has(Trait::Pious) ? t_.pact_break_at_pious : t_.pact_break_at))
                break_pact(r, bb);
        }
        int offer = -1;
        float best = t_.pact_propose_at;
        for (size_t b = 0; b < n; ++b) {
            const RealmId bb = static_cast<RealmId>(b);
            if (bb == r || w_.has_pact(r, bb)) continue;
            const float o = opinion(r, bb);
            if (o > best) { best = o; offer = static_cast<int>(b); }
        }
        if (offer >= 0) {
            const RealmId to = static_cast<RealmId>(offer);
            if (spend(r, Pool::Messengers, t_.pact_cost)) {
                if (R.player[to]) fire_letter("pact_offer", to, r);
                else propose_pact(r, to);
            }
        }
    }
}

}  // namespace sharrum
