# Phase 13 — Espionage, proxies and non-state actors

Built on `chatgpt/meridian-development2` from `51ec60e`, 2026-12-14. Open Diplomacy → Intelligence or launch with `--nation 126 --diplomacy 6`.

## Verification

- The initial Release suite passed 260 of 262 tests, including five-seed one- and ten-year determinism. Both failures passed individually after correcting assumptions about simulation outcomes. All seven intelligence scenarios passed, including three added after the full run started. The full suite was not rerun after the fixes.
- The 2029 technology test now uses the observer's maximum active era while retaining both US research checks. Japan led seed 1 in 2029. In the army budget test, South Korea fielded five units and lost them during the 2000 war. Check upkeep for everyone and require fielded units and recorded losses if none remain.
- All five seeds ran to 2050 and passed the existing sanity checks. The separate 1999–2002 runs with intelligence counters passed the new checks with 225 operations, 95 incidents and 21 aid packages. The three-year window failed the oil peak and conflict frequency checks, both of which passed through 2050.
- Godot 4.4.1 .NET built and launched headlessly. The Intelligence tab was checked under Xvfb at 1280×720. Software rendering in the cloud does not establish frame rate on player hardware.
- The isolated ten-year benchmark passed all seven checks. Monthly snapshots took 20.1 ms after sharing identical order lists, compared with 20.8 ms on the base commit. Monthly pulses took 142.2 ms and one game year took 2.10 seconds.

## Decisions (2026-12-14)

- One funded target per agency keeps smaller countries affordable. Other networks retain progress. A mission consumes six paid months, including on failure. Defense has separate upkeep. Both costs scale with GDP.
- Roll success and exposure independently. Exposure grants a two-year claim using the existing war justification, without creating permanent cores. An AI victim may also impose an embargo. A fabricated claim uses the same expiry.
- A neutral sponsor can transfer treasury, restore a depleted division or send reserves to a war participant. Volunteers enter the recipient's manpower pool. The sponsor retains no command and never enters the war.
- Track one active movement per country to bound the monthly cost. Units are local strength, not separate map armies. Funding sustains the movement. Separatists raise separatism, insurgents undermine legitimacy, cartels skim treasury and terror networks reduce approval. A garrison, a PMC contract or a negotiated settlement can end the pressure.
- Corporate theft targets the wealthiest firm headquartered in the selected country. Election spending backs the strongest opposition faction. Command sabotage sets a 90-day window. Phase 14 will add nuclear eligibility and deterrence effects, so the AI skips command sabotage for now.

## Playtest checklist

1. Launch with `--nation 126 --diplomacy 6`. Choose a rival and fund a network. After six paid months, try propaganda and check the outcome.
2. Switch focus between two countries. Is retaining progress worth the monthly cost? Compare the exposure risk of discrediting a leader with ordinary operations.
3. Find a foreign war and support a participant. Check that funding, arms or volunteers change the recipient's position while you stay neutral.
4. When a movement alert appears, compare sending a garrison, hiring contractors and negotiating a settlement.
