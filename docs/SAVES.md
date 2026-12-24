# Saves that last

A save from any earlier version must open in the current build. `OldSaveTests` loads one real save from every save version, plays two months, and saves it again. It runs with every test run, so also before every release.

- Samples: `src/Meridian.Sim.Tests/samples/`. Versions 2 to 20 share one file, and later versions have a file each. Each was written by the build that introduced that version, on seed 7, in March 1999.
- Version 1 has no sample. It was a clock without a world.

## When the save version goes up

1. Raise `SaveGame.CurrentVersion` and add a migration, even an empty one.
2. Build, then write the new sample: `python3 scripts/sample_save.py`.
3. Commit the sample. `EveryPlayableVersionHasASample` fails until you do.

Never replace an old sample. If one stops loading, fix the migration.
