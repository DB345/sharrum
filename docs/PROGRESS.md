# Progress

**Current phase:** Phase 1 — The world map (next)

## Completed
### Phase 0 — Foundations (2026-12-11)
- Solution: `Meridian.sln` with `src/Meridian.Sim` (pure C#, no Godot), `src/Meridian.Sim.Tests` (xUnit), `src/Meridian.Headless`; Godot 4.4.1 .NET client in `client/`.
- Sim core: `GameDate` (exact Gregorian calendar), `Clock` (daily tick, monthly/yearly pulses, hourly sub-step API), seeded `Rng` (xoshiro256**), `EventBus`, `ICommand` pipeline with stable type names, `IdAllocator` for stable entity IDs, `ISimSystem`/`IHourlySystem`, `Simulation` facade, and a read-only `ISimView` for the client.
- Content: `ContentLoader` validates every `content/*.json` against `content/schemas/*.schema.json` and reports all errors with location. `content/defines.json` holds the time, perf-budget and client settings.
- Save/load: versioned gzip JSON with a state-hash integrity check and a migration hook. `StateHash()` is used everywhere.
- Headless runner: `--seed --until --report --bench [--years N --enforce] --snapshot-every --snapshot-dir --load --content`.
- Scripts: `scripts/test.sh`, `scripts/observe.sh [UNTIL]`, `scripts/bench.sh [YEARS] [--enforce]`, `scripts/client.sh [PNG]` (set `GODOT=` to the Godot .NET binary).

**Definition of done, verified:**
- `dotnet test`: 48/48 pass (calendar over 1999–2200 against `DateOnly`, leap years incl. 2000/2100, 73,414 days / 2,412 monthly / 201 yearly pulses, RNG determinism and state round-trip, determinism with a command script on seeds 1–5 at 1 and 10 years, save → load → same hash and same future, corrupt/newer saves rejected, content validation rejects bad JSON, wrong types, out-of-range values, unknown keys, missing keys/files/schemas, and end-before-start).
- Observer to 2050 on seeds 1–5: no exceptions. A full 1999→2200 run takes 0.16 s, and resuming from the 2149 snapshot gives the identical final hash.
- Benchmark (empty world): 0.0005 ms per daily tick. The budget is enforced from Phase 3.
- Client: builds, launches under xvfb (Mesa llvmpipe), and shows the date advancing with pause/speed controls (screenshot via `scripts/client.sh`).

## In progress
_(none)_

## Blocked
_(none)_

## Environment notes
- The cloud dev container has no .NET or Godot preinstalled: `apt-get install dotnet-sdk-8.0`, and Godot from `github.com/godotengine/godot/releases/download/4.4.1-stable/Godot_v4.4.1-stable_mono_linux_x86_64.zip`.

## Playtest checklist for the owner
### Phase 0
1. Open `client/` in Godot 4.4 .NET and press Play. The date should read 1999-01-01 and be paused.
2. Press Space, then 1–5. The date should advance faster at each speed, and Space should pause it again.
3. Run `scripts/observe.sh` and open `reports/latest.json`. Check that the report shape is useful to you (it will grow with each phase).
4. Edit `content/defines.json` with a typo (e.g. rename `hours_per_day`) and run the headless runner. Is the error message clear enough?
