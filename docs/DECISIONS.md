# Decisions Log

Record every design or technical choice here: date, decision, reason. Do not relitigate entries without the owner's approval.

## Owner decisions (2026-12-11)
- **Setting:** real-world map, real countries under **fictional names**; no real leaders, companies or flags.
- **Dates:** 1 Jan 1999 → 1 Jan 2200.
- **Mode:** sandbox; single-player only; tutorial later.
- **Conquest:** EU4-style simplicity; it must be fun.
- **Navy:** EU4-style. **Air:** HOI-style air superiority. **Drones:** attach to armies OR contest air superiority; very vulnerable alone.
- **Map:** provinces and regions.
- **Time:** real-time with pause, **daily ticks** (owner confirmed). Combat, air and naval engagements resolve in hourly sub-steps behind the scenes. This is final; do not revisit.
- **Nukes:** deterrence only. Deterrence can be weakened by projects (missile defense), espionage, collapse, treaties and upkeep, and every gap is temporary.
- **Corporations:** several competing corporations per sector, competing for countries and resources, influencing elections and demand.
- **AI goal:** every nation pursues maximum power through opportunistic expansion and domestic improvement.
- **Engine:** Godot 4 (.NET), C#, with the simulation as a standalone library.
- **Scope:** full-scale game, built layer by layer.

## Phase 0 — Foundations (2026-12-11, Claude)
- **Godot 4.4.1 (.NET), .NET 8 SDK.** Godot 4.4.1 is the newest stable .NET build that targets net8.0 cleanly; the client csproj uses `Godot.NET.Sdk/4.4.1` and references `Meridian.Sim` directly.
- **Client is not in `Meridian.sln`.** `dotnet test` stays fast and needs no Godot; the client is built by `scripts/client.sh`.
- **Renderer: GL Compatibility.** It runs under xvfb with Mesa llvmpipe for headless screenshots, and flat-color placeholder art doesn't need Forward+.
- **Tick order:** (1) apply queued commands in sequence order, (2) hourly sub-steps (24) only if an hourly system has active work, (3) daily systems, (4) advance the date; on entering the 1st of a month run monthly systems, then on 1 January run yearly systems. 1999-01-01 itself fires no pulse; the campaign has exactly 2,412 monthly and 201 yearly pulses.
- **RNG:** xoshiro256** seeded by SplitMix64, with unbiased bounded ints (Lemire). One stream lives in `GameState`; `Rng.Derive(salt)` gives per-entity child streams without advancing the parent.
- **State hash:** SHA-256 (first 128 bits) of the canonical camelCase JSON of `GameState`. Every collection in state is sorted (`SortedDictionary`, lists in ID or sequence order).
- **Save format:** gzip-compressed JSON envelope `{format, version, contentHash, stateHash, state}`. Loading checks the stored hash (detects corruption), rejects newer versions, and upgrades older versions through per-version migrations. A content-hash mismatch is allowed (so content can be tuned mid-campaign) and is recorded.
- **Commands:** `ICommand { Validate, Apply }` with a stable `[CommandType("ns.name")]` used as the JSON `$type`. Commands are discovered by reflection. A rejected command raises `CommandRejectedEvent` and changes nothing else. Pending commands are part of saved state.
- **Event bus:** queued FIFO, flushed after each tick stage, and never saved (the queue is always empty between ticks). Handlers are wired by systems in `Initialize`.
- **Systems are stateless.** All state lives in `GameState`, so a loaded game is identical to one that never stopped (verified by test, and by the 2149 snapshot → 2200 headless run matching the uninterrupted hash).
- **Content validation:** each `content/X.json` must have `content/schemas/X.schema.json` (JSON Schema 2020-12, via JsonSchema.Net). All errors are reported together with file, JSON pointer or line/column, and keyword. Schemas use `additionalProperties: false` so typos in defines are caught. Semantic checks (e.g. end date after start date) run after the schema checks.
- **Defines:** nested JSON flattened to dotted keys (`time.hours_per_day`). Keys starting with `$` are comments. A missing key throws an error that lists the section's known keys. The performance budgets and client speeds also live in defines.
- **Client speeds:** 1/3/8/20/120 days per second, capped at 8 ticks per frame (speed 5 ≈ 3 s per year when the sim is fast enough; the GDD needs ≤ 60 s).
- **Placeholder `HeartbeatSystem`** (a monthly RNG random walk in `heartbeat.*` variables) exists only so the determinism and save tests exercise the RNG and every pulse. Remove it, together with its defines, once Phase 3 systems use the RNG.
- **Generic `core.set_variable` / `core.add_variable` commands** stay as debug/test commands.
