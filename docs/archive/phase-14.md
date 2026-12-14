# Phase 14 — Nuclear deterrence

Started from `c8095b1` on `chatgpt/meridian-development2`. Open Diplomacy → Deterrence with H or launch with `--nation 147 --diplomacy 7`. The Intelligence tab remains at index 6.

## Decisions (2026-12-14)

- This is a diplomatic status system. The schema fixes `deterrence.NUKE_LAST_RESORT_ENABLED` to false. There is no firing command. Starting tiers are a gameplay approximation for 1999, configured by country code in `defines.json`.
- A protected party keeps its cores and government in a settlement. Foreign holdings still use the existing occupation, capital and share rules. In direct wars between powers, protected core occupation contributes at most 20 points per side. Other contributions are unchanged.
- Protection is evaluated for each pair. A completed defense project offsets a matching or lower tier for the sponsor only. Defense stops at Regional. A temporary gap instead suspends the affected state's protection globally. The political map shows I, II or III for a tier, + for a developing state and ! for a gap.
- One public project can run at once. Acquisition takes 72 funded months per tier and defense takes 48. Prerequisites use existing technology branches and market state. Missing funds or inputs pause progress. Industrial damage can also suspend acquisition. A project can lose progress to an intelligence order or be ended through peace. The separate peace restriction lasts 1,825 days.
- The old intelligence prototype's 90-day deadline is 270 days for new disruptions. A repair shortens the remaining time to 45 days and cannot be bought again while it would have no effect. The AI prioritizes repair, then reviews strategic projects and pressure on rivals annually. Existing proxy support remains available.
- Coups, minimum stability and transitional rule count as instability. The game has no separate civil-war flag, so war during an active separatist movement also counts. A fresh episode can produce a loose arsenal event and legitimacy loss. Remaining unstable does not reset the timer every month.
- The economy budgets strategic commitments before settling the monthly balance. Default pauses funding. A military allocation below upkeep adds arrears. A funded month clears one month of arrears. A year of accumulated missed upkeep costs one tier. Arms treaties exchange a tier and a temporary acquisition freeze for removal of bilateral sanctions. Council measures retain their own rules.
- Version 1 saves are checked against their original hash before migration. When a campaign resumes, surviving starting powers receive their configured tiers once. Version 2 stores all subsequent changes. Existing dates and intelligence progress carry over.

## Verification

- The initial cash-only model lost all eight powers in four of five seeds by 2009. Moved recurring expenses into the budget and added checks for the opening decade and a zero-cash treasury.
- The original conflict test selected a protected opponent. The updated cases hold the claim constant and vary protection, confirming that an active guarantee prevents automatic escalation and a gap restores it.
- Loaded a real save from the Phase 13 executable, advanced the date and checked the eight tiers in the resulting version 2 file. Added a corruption check and a test for preserving intelligence progress and subsequent tier changes.
- Rendered the Deterrence tab and political map at 1280×720 in Godot 4.4.1 .NET under Xvfb.
- Revised budget runs finished on seeds 1–5 through 2050 with all sanity checks passing. All five retained eight powers through 2009. Final totals were 33, 32, 37, 31 and 24 powers. The five campaigns recorded 408 completed projects, 20 arms treaties and 13 loose arsenal events. Playtest the pace of expansion because the design sets no target for 2050.
- Seed 3 started its first world project in 2047. The previous test sampled just January 2024, when only three of the five observer seeds had started projects. The updated test checks participation monthly through 2050, retaining the original 25-year checks for research, licensing or gifts, and focus.
- The Release suite passed 277 of 278 tests before updating the project timing test. The revised test passed on rerun alongside all nine deterrence tests. After optimizing opinion reuse, 23 presentation, snapshot, opinion and deterrence tests passed. The full suite was not repeated after those final edits.
- The client and observer built cleanly. The ten-year benchmark passed all seven enforced checks. Monthly snapshots fell from 25.1 to 21.3 ms after using the existing scoped diplomacy cache for treaty previews and map colors. Monthly pulses averaged 178.2 ms. Both are within the configured 20% tolerance, above the nominal 20 and 150 ms targets. A year averaged 2.57 seconds.

## Playtest checklist

1. Open Diplomacy → Deterrence (`--nation 147 --diplomacy 7`). Compare tiers and public projects with the political map markers.
2. Check the monthly Strategic commitments line in Budget. Try a project and compare progress during funded months and interruptions.
3. Compare a settlement with a protected country against one during a gap. Check that the core and government options disappear again when protection returns.
4. Watch a crisis alert and compare the natural recovery date with the cost of faster repair. Try the arms treaty when sanctions are in effect.
5. Watch the number of powers by 2050. Do 24–37 powers across five seeds make territorial settlements too restrictive?
