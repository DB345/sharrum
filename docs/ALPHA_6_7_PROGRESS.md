# Alpha 6.7 verification log

**6.7.4 · 20 December 2026** — [seasonal surfaces and motion](ART_REVIEW_6_7_4.md) includes the Windows verification record, camera controls, two rendering benchmarks and outstanding playtests.

The 6.7.3 [materials and motion](ART_REVIEW_6_7_3.md) review records the comparison with 6.7.2, the regression run, visual checks, measured pose costs and open hardware tests.

For the later 6.7.2 art pass, see [preview verification](ART_REVIEW_6_7_2.md).

A separate [6.7.1 visual preview](ART_REVIEW_6_7_1.md) follows this release. The measurements below apply only to 6.7.

Base a8aef705 on chatgpt/meridian-alpha. Presentation branch chatgpt/alpha-6.7-visual-overhaul. Windows payload and latest production code at 91ba3b10. Later changes are diagnostic scripts, workflow checks and documentation. No change to src, content, the simulation RNG, Claude branches, command semantics or save format.

**Release state** — Windows x64 alpha verified on December 20, 2026. The remaining art and hardware checks are listed in the release notes. Read [phase status](ALPHA_6_7_MASTER_PLAN.md), [audit](UX_AUDIT_6_7.md), [release notes](ALPHA_6_7_RELEASE.md), [measurements](ALPHA_6_7_PERFORMANCE.md) and [asset register](ASSET_REGISTER.md).

## Recorded milestones

| Evidence | Scope |
| --- | --- |
| [6.6 baseline](https://github.com/DB345/sharrum/actions/runs/50582958489) | Instrumented survey, 84 JPEGs per full size and two 1440p modes. Observer outputs initially landed under a different working directory. The rerun uses absolute report paths |
| [Regression](https://github.com/DB345/sharrum/actions/runs/50585050941) | 418/418 simulation tests and sanity checks. Five 2050 observer hashes match the separate baseline. Simulation source unchanged throughout |
| [Survey](https://github.com/DB345/sharrum/actions/runs/50632507182) | 87 JPEGs per full size. Supplemental regional and model captures. 1440p includes two benchmark views only |
| [Client 44a9a49a](https://github.com/DB345/sharrum/actions/runs/50632683885) | Rendered campaigns with UI input and isolated profiles. Found and fixed a Pacific sea-zone triangle edge miss and save/reload scene callbacks earlier in the cycle |
| [Timing and film](https://github.com/DB345/sharrum/actions/runs/50632855965) | 168 actual Italy viewport frames, a local host restart and ten-year headless timing |
| [End date](https://github.com/DB345/sharrum/actions/runs/50632978516) | Both seed-1 campaigns match through 2200. See performance report for the hash |
| [Settings diagnosis](https://github.com/DB345/sharrum/actions/runs/50633620131) and [retest](https://github.com/DB345/sharrum/actions/runs/50634057383) | Reproduced an invalid polygon on switching to Low. Traced to front-line markers, replaced their triangulation with direct triangles and reran all four settings without recurrence |
| [Paired performance](https://github.com/DB345/sharrum/actions/runs/50633884447) | Same machine, resolution and camera for both versions and reduced detail |
| [Candidate play](https://github.com/DB345/sharrum/actions/runs/50634382995) | China war and sailing, repeated map selection, peace choices, persistence, overseas movement, national departments and eight economies |
| [Campaign exercises](https://github.com/DB345/sharrum/actions/runs/50634551800) | Tax, recruitment, air, settings and two-seat loopback. After a host restart the rendered client joined February with the same nation as the local January campaign. Ready and unready worked, local files were locked and January returned on leaving. The first test had failed to close the pending briefing |
| [Windows](https://github.com/DB345/sharrum/actions/runs/50634382989) | 91ba3b10, Windows x64 client and self-contained host, scan, scripted launch and supplemental tests |
| [Native startup](https://github.com/DB345/sharrum/actions/runs/50634897566) | Windows virtual machine startup checks on the scanned payload |

## Scope of the evidence

The tests use actual Godot input events and the rendered 4.4.1 .NET client. Some scenarios set a camera, nation, war, exhausted opponent or market crisis directly. Observers and the loopback service are separate headless checks. Report tested actions individually. An accepted movement order does not prove arrival, combat, or an AI response. The asset gallery is a diagnostic view. Live formation screens are also supplied.

The known AI discrepancy is reproducible. Seed 1 reached 2050 with 76 wars and one recorded land battle. The five runs recorded 386 wars and 12 land battles in total. Claude should first compare recorded events against actual combat starts, legal targets, front assignment, access, lift and attrition on the independent simulation branch. Do not infer a cause from counts alone.

### Pacific and campaign details

- [Passage](https://github.com/DB345/sharrum/actions/runs/50635329316) started the US, searched for China, confirmed the war and opened Trade. A real US fleet (71) accepted a right-click order to a repeated western Pacific sea zone (70). Its planned path went from zone 32 at 177.4°W to 42 at 173.1°E. The probe observed a longitude change over 180° on February 3, 1999, checked the same fleet ID one world width away and saw arrival on February 9. Close-up captures include motion, route and wake. This did not establish that China independently engaged or verify every trade-route animation.
- All eight economies exercised production, partial mobilization and manual interest-rate orders. An overseas order targeted a US island. Its accepted destination was checked. Arrival of the ground force remains unverified. A separate prepared battle tested reinforcement, withdrawal and history. Fresh and exhausted opponents exercised different peace responses.
- Confirmed the February hover comparison against January, the tax mix preview, policy restoration, minister appointment, pledge, reserve release, summit, export controls, Hormuz closure and reopening, corporate bid guarantee, US recruitment and an air wing stood down and reassigned. Simulation and rendered tests serve different purposes.

### Index and pointer checks

The [full-checkout verification](https://github.com/DB345/sharrum/actions/runs/50635635130) regenerated the source map and verified the 98-family inventory against the actual client tree. The first small-screen reachability job exceeded its 1,460 s timeout after 483 unobstructed button centers on the main screen, Budget, Trade, Technology, Energy and Corporations. It saw 21 of 23 delayed tooltips and one unexpected province miss. The follow-up split the remaining panels, allowed delayed tooltips to settle and accounted for air contacts.

The split checks completed with 23/23 map tooltips, 45/45 land selections, both drag directions and 268/268 remaining button centers. The single earlier province miss coincided with an air contact at the same pixel. See [pointer verification](UX_AUDIT_6_7.md) for filters and the original partial result.


## Distribution verification

[Run 50634382989](https://github.com/DB345/sharrum/actions/runs/50634382989) succeeded on 91ba3b10. ClamAV scanned 586 files including the export archive and reported 0 detections. The campaign job produced 59 PNG files, confirmed the drag, zoom, search and country picker paths and started Italy. All 34 supplemental tests passed. These tests overlap the full regression suite.

Downloaded and decompressed both the scanned development upload and [final GitHub artifact](https://github.com/DB345/sharrum/actions/runs/50634382989/artifacts/17370925669). Both ZIP directories had 585 unique entries and 344,539,845 uncompressed bytes. All file paths and individual SHA-256 values matched. Verified the two executables, resource pack and managed client against hashes collected on the Windows runner. The downloadable copy supplied with the report contains the exact tested ZIP. See the [release notes](ALPHA_6_7_RELEASE.md) for the two archive hashes.
