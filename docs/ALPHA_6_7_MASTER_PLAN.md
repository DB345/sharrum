# Meridian 0.1.0-alpha.6.7 · Presentation

**6.7.4 preview.** Phases 3, 4, 6 and 8 have a new pass on [seasonal surfaces and motion](ART_REVIEW_6_7_4.md). Phase 9 now has comparable renderer and pose costs. Phase 10 still needs consumer hardware tests and longer campaign coverage. Phase 11 remains a private preview.

**6.7.3 preview.** The follow-up to phases 3, 4, 8 and 9 covers [materials and motion](ART_REVIEW_6_7_3.md). The next performance gate is a representative consumer GPU with several moving classes visible simultaneously. The status table below belongs to the original release.

Follow-up to phases 3, 4, 6 and 9. [Alpha 6.7.2](ART_REVIEW_6_7_2.md) adds model and city refinements on the separate preview branch. The table below describes the stable 6.7 release.

Base a8aef705 on chatgpt/meridian-alpha. The development branch is chatgpt/alpha-6.7-visual-overhaul. Keep game rules, source data, save format 12 and Claude's branches intact. The [progress log](ALPHA_6_7_PROGRESS.md) records builds, known gaps and the continuation point.

| Phase | Status | Acceptance evidence and outstanding scope |
| --- | --- | --- |
| 1 Audit | Core survey complete, partial state coverage | Compare [baseline and redesign](UX_AUDIT_6_7.md). Retain all [98 order families](COMMANDS_6_7.md). Continue rare modal and list states |
| 2 Atlas | Implemented | Check relief, seasonal cover, depth, inland water, ownership and repeat clicks. Further survey of major deltas and estuaries remains |
| 3 Forces | Implemented, art pass partial | One lead, counter and shared pose tests. Refine air and naval motion and dense mixed stacks |
| 4 Places | Partial | Local skyline, industrial share, damage, freight and lighting. Further work needs reliable site or traffic data |
| 5 Navigation | Implemented | Department search, specialist links and fiscal separation. Preserve all editors and shortcuts |
| 6 Design | Implemented, responsive review partial | Shared style and HUD. Check large text, long names, modal stacking and resizable tables |
| 7 Decisions | Partial | Treasury, industry, supplies, research and history. Extend relationship views and state-specific explanations |
| 8 Atmosphere | Partial | Water, cloud, vegetation, districts and sound transitions. Validate physical audio and distant weather |
| 9 Performance | Measured on CPU renderer | [Paired 1080p and resolution survey](ALPHA_6_7_PERFORMANCE.md). Native GPU measurements remain open |
| 10 Play | Primary scenarios exercised | Eight countries, test suite, observer hashes, campaign commands and private host. Continue long wars and remote multiplayer |
| 11 Release | Alpha package verified | [Package evidence](ALPHA_6_7_PROGRESS.md), clean scan, Windows startup, matching file hashes, regenerated index and handoff |

## Development commands

Use a full checkout. Read CLAUDE.md. Run `python3 scripts/command_inventory.py --check` against the prior inventory before updating references, then `python3 scripts/command_inventory.py` and `python3 scripts/codemap.py`. Review differences. Use `bash scripts/test.sh -c Release` and `JOBS=2 bash scripts/observe.sh 2050-01-01` for the regression and observer checks.

On the development branch the visual workflow reads the latest commit message. Choose the relevant jobs. A plain push starts the Windows workflow. Add `[sim only]` to a documentation or diagnostic push to avoid an unnecessary Windows export. Do not use this flag to validate a release.

| Marker | Job |
| --- | --- |
| `[audit]` | Four-size visual survey including two 1440p benchmark views |
| `[verify index]` | Full checkout inventory check and regenerated code map |
| `[reach]` | Isolated map, Politics, Military, Diplomacy and Ledger follow-up |
| `[play]` | Campaign scenarios, department navigation, field commands and save/load |
| `[exercise]` | Presets, air and recruitment, live join and disconnect. Optionally add `[trace polygons]` for a disposable instrumented checkout |
| `[coverage]` | Small-window button and selection checks plus paired full-length campaigns |
| `[paired]` | One-machine 1080p baseline, High and Low |
| `[film]` | Continuous viewport capture and loopback restart |
| `[regression]` | Complete simulation suite and 2050 observer reports |
| `[timing]` | Headless budget checks |
| `[native 6.7]` | Windows runtime check of the pinned scanned artifact. Update the tested run number when a newer signed-off artifact is available |

The play matrix selects one group per push. Use separate pushes for play, coverage and exercise. Inspect the job logs and artifacts even on a green workflow. A timed-out probe, a skipped job or a missing image provides no pass evidence.
