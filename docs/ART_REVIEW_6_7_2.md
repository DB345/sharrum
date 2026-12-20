# Alpha 6.7.2 · Cities and formations

This visual preview continues [6.7.1](ART_REVIEW_6_7_1.md) on `chatgpt/alpha-6.7.1-models-and-borders`. Build [f9ce905c](https://github.com/DB345/sharrum/commit/f9ce905c8c85d4d8fd6e4c68793d494ca1ed6bc5) preserves the stable branch, simulation, content, protocol and save format.

## Explore

Select a visible province or inspect a land formation. **Expand** opens a study of the selection at that instant. Drag horizontally to change the angle, use the wheel to zoom, and close the window to return. The simulation clock is unchanged. Use **Artwork** to see the original illustrations. With city rendering off, the card defaults to artwork and builds the 3D city only on request.

Compare the coastal blocks of Rome, the waterfront of Tokyo, arid Cairo and Washington. F6 cycles night modes. These are neighborhood portraits based on the game's province geography and urban data. Their street plans, ships and individual buildings are illustrative. They do not locate national industries, supply routes or combat targets.

## Changes

- A seeded city scene replaces the generic canal and repeating boxes. Density draws on urban population and infrastructure, with a minimum civic center for capitals. Six regional architectural motifs, tree cover, low roofs, courtyards, stepped towers, civic squares, lit windows, industrial sheds and quays vary by province. Night uses local darkness and urban lights. War effects come from the existing province intensity.
- On the map, perspective roof faces, smaller contrasting windows, softer street lighting and graded towers replace the uniform rectangles. Ports, landmarks and army markers retain their existing purposes.
- Infantry uses shaped fabric, a fitted carrier, boots, helmet, goggles and gloved hands. Special forces kneel at an angle that separates the legs. The inspection ground uses a painted mesh with low foliage, a worn lane and atmospheric depth.
- Tracked armor, artillery, the eight-wheel mechanized vehicle and the three-axle air-defense truck have distinct profiles. Aircraft changes include fuselage cross sections, nacelles, wing strakes, a dedicated scout shape and canted tail surfaces. Ship refinements focus on the submarine sail, hull details, bridge glazing and deck rails. The carrier and sea transport retain their 6.7.1 designs.
- The campaign uses its existing unit classes, counter values and map selection logic. The city and field studies are new art code, with no new external media.

## Evidence

- [Baseline run](https://github.com/DB345/sharrum/actions/runs/50667150689) captured 13 live inspector cases and five campaign views. The comparison also uses the 6.7.1 model gallery.
- [Review run](https://github.com/DB345/sharrum/actions/runs/50668726137) produced the model gallery, campaign captures and 384 inspector frames. The review movie uses 20 fps with added captions and an automated camera. This run's first drag test failed because it submitted motion without a preceding press. Its package is superseded.
- [Final run](https://github.com/DB345/sharrum/actions/runs/50668945186) repeats the study after indexing and caching the terrain. Press, drag, release and wheel events reached both the armor and harbor dialogs under Godot 4.4.1 .NET. Both moved by −0.228 radians and zoomed to 1.12×. The study job captured 13 scenes plus the two dialogs. No render errors were reported. Software rendering warned that V-Sync could not be set.
- A separate local Godot 4.8 headless check instantiated all 16 pieces, exercised moving and firing transforms, switched six city styles and checked view reuse. In 18 successive inspector selections per class the middle sample after sorting fell from 129 to 9 ms for infantry and 181 to 6 ms for armor after caching. These include cache hits and measure script-side scene construction only. The local harness substituted the unavailable illustration preload. This is not a GPU benchmark or a frame-rate result for the Windows build.

The 19-pair review contains 38 original PNG renders and uses no network resources. The browser controls were exercised in a Node DOM test double. The silent video is an inspector showcase, not an interactive campaign recording. Its captions use installed DejaVu Serif and Sans. No font files were added to the game. It was captured before the final terrain cache optimization. Army comparison stills use the final optimized terrain.

The Windows build passed 34 targeted tests, the 98-family campaign order check, 313 political adjacency checks, exclusion of the mouse harness and the existing ClamAV gate. ClamAV reported 586 scanned files and zero infected. The downloaded ZIP passed a second archive test. The game content folder matched the previous preview byte for byte. GitHub artifact 17383093531 is 173,190,813 bytes with SHA-256 `0a058cfee0f1b6bd054263b6b55dcad800b41f8069872d829d3953769ff7f94e`.

The Windows runner rendered North Tokyo 3 with the new waterfront district in the province card. The executable, PCK, client DLL and host executable matched the downloaded archive by SHA-256. Both client and host reached 1 February 1999. The Microsoft Basic Render Driver fell back to ANGLE. The 1028 × 749 capture clips controls on the right of the HUD, so use at least 1366 × 768 for this preview. The capture is unsuitable for judging hardware frame rates.

## Remaining checks

Check realistic frame pacing on a physical PC, especially large battles and dense metropolitan areas. At very close range the low-poly foliage, repeated facades and simplified hands are visible. Some sky and water effects are stylized. Special forces and field terrain need further animation work. The preview uses targeted tests. The full 418-test baseline was not rerun. The portable executable is unsigned.

Before any stable promotion, check the inspector at high interface scale, the day-night boundary under pause, low graphics, a change of control and combat in a coastal province. Compare multiple countries, confirm imported saves and exercise multiplayer with the same build.
