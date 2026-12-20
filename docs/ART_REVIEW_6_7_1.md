# Alpha 6.7.1 visual preview

This review branch starts from [stable 6.7](https://github.com/DB345/sharrum/commit/76b41ca3a5dabf0efd2b47b0f53700d3f9ff3094). The [preview code](https://github.com/DB345/sharrum/commit/9e5d2e9840915fd847a07a72639a06e769fce43d) changes client art, rendering, packaging and checks. Simulation code, content, saves and network rules remain at 6.7.

## Reading the map

The original political layer explicitly styled 25 starting nations and took other colors from the simulation. The new client palette covers 194 starting nations. New states retain a fallback. The colors reflect familiar national associations and artistic choices about neighboring countries.

| Nation | Alpha 6.7 | Preview |
| --- | --- | --- |
| France | #BB4651 | #366BC3 |
| Italy | #3675A0 | #30995B |
| Portugal | #BAD15E | #205990 |
| Spain | #DDAC52 | #E0A138 |
| Germany | #374D6D | #505966 |

At strategic scale, relief contributes more light and shade and less local soil color. The light center of a frontier sits inside a dark stroke. Borders gain weight at close zoom and where neighboring swatches have similar brightness. Political and Terrain use this treatment. Province lines and thematic color scales remain separate.

The test uses Euclidean distance in OKLab on source sRGB colors, with an internal review threshold of 0.13. It checks 313 distinct pairs of owners of adjacent starting provinces. For 6.7, take the explicit overrides from MapView.Art.cs and fall back to the country color in content/countries.json. Fourteen pairs fell below the threshold, with Benin and Nigeria closest at 0.0245. The preview has zero below the threshold. Brazil and Guyana are closest at 0.1313. These figures do not predict contrast after lighting or guarantee accessibility for color vision differences.

## Reading a formation

The counter remains the source for strength and formation count. The game shares a model per class and pose. The geometry represents broad roles without assigning individual real-world equipment.

- Infantry and special forces use tapered clothing, a revised stance, layered webbing, optics and equipment.
- Armor uses a low faceted turret. Artillery has a higher rear housing. Wheeled units have cab and wheel details. Tire, glass and bare steel parts use a separate finish.
- A broad swept bomber and a high-tail transport replace the similar four-engine outlines. Smaller aircraft retain more of their previous geometry.
- The destroyer and patrol vessel have distinct hulls, deck plans and superstructures. The submarine has a contoured hull. The carrier has an angled landing area and parked aircraft. Cargo bays and cranes break up the sea transport profile.

## Verification and next review

[Build and capture run](https://github.com/DB345/sharrum/actions/runs/50666223809). To reproduce from this branch, use `[proof]` for the two capture jobs or `[preview x64]` for the scanned export and Windows check. Add `[baseline]` to a proof run to repeat the old map cameras against the pinned stable commit.

Recorded on 20 December 2026

- The Linux software renderer produced nine 1600 × 900 Godot 4.4.1 .NET captures. The only warning in the capture logs concerned unsupported V-Sync. The comparison uses the same five map cameras against 6.7 plus the original 6.7 release gallery and campaign captures.
- The palette guard, 98 order families, 34 targeted tests, archive checks and release harness exclusion passed. This preview did not rerun the full 418-test baseline suite.
- The existing ClamAV step reported 586 files scanned and zero infected. The downloaded Windows x64 artifact passed a second ZIP integrity check. The download SHA-256 matches the Actions upload digest, `3bc61389388ff946ca770140b8c76f30fd5ee95f25d8e93d45be5a93abdba5f6`.
- The native Windows client and bundled host advanced to 1 February 1999 in separate checks. The client executable, pack, client assembly and host executable matched the SHA-256 values from the native run. As in 6.7, the virtual adapter fell back to ANGLE and constrained the requested 1366 × 768 capture to 1028 × 749. The HUD clips on the right at that width. The portable executable remains unsigned.

### Playtest checklist

1. Compare western Europe at 2.1× and Iberia at 5×. Follow the Pyrenees, the Alps, Portugal and the low countries. Inspect Benin and Nigeria under vegetation.
2. Check High with combined formations at 10× in Rome. Toggle counters, models and combined presentation. Compare the gallery to normal scale. Check marker selection and stack expansion.
3. Recheck movement under combat, dynamic ownership, the date line and frame pacing on target hardware. The new path strokes and additional geometry warrant a real GPU comparison. Retest color vision accessibility with players.

The current designs are stylized procedural pieces. Fine details fade at map scale. The preview has no new simulation features or performance claims.
