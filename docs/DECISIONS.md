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
