# Phase 19 · UI completeness and polish

## Phase 19.1 · GDD §19 panel audit

| Area | Findings and changes |
|---|---|
| Top bar and alerts | A clipped strip hid key values. Added a scrollable second row with legitimacy, manpower and shortages. Alerts now open their relevant panels or offer choices. |
| Outliner | Existing forces, wars and projects were mixed with duplicate placeholders and overflowed the viewport. Added a scrollable list and intelligence activity. |
| Ledger | Only nations were comparable. Added sortable corporations, resources and blocs. |
| Map and nation | Added the missing nation overview from the country name and province panel. Long province details now scroll. |
| Existing panels | Budget, technology, corporations, diplomacy and politics have dedicated views. Wars live in Army, intelligence in Diplomacy and climate in Energy. |
| Follow-up at the time of the audit | Full breakdowns in 19.2. Diplomatic offers have a choice popup. General event narratives and choices remain in 19.3. Settings, save/load, autosave and campaign summary follow in 19.4. Full speed-five observer test in 19.5. |

Release verification on 2026-12-16 passed 315 tests. The final trade-coordinate change passed a separate frame round trip. A seed 1 observer reached 2050 and the ten-year headless benchmark met every enforced budget. Two Godot windows joined a local host, advanced a month and exited cleanly. Eight concurrent native endpoint clients synchronized independent views. Hardware rendering performance and remote network play remain unverified.

## 19.2 · Explanations

The client renders simulation breakdowns for calculated values, including the [world market](../screenshots/phase19-market.jpg), national accounts, project funding, generation and faction voting. Hover a ledger cell to inspect the corresponding nation, company, resource or bloc. Raw measurements without a simulation formula show their row context. The UI does not infer arithmetic from rounded text.

## 19.3 · Event decisions

Political headlines and alerts combine the recorded facts with narrative text from `content/events.json`. The matching schema checks the required entries. Political messages link to the government or nation. [Emergency alerts](../screenshots/phase19-event.jpg) allow changing the relief policy, unused development funds offer investment choices, and diplomatic proposals can be accepted, declined or deferred. The choices use the existing simulation commands.

## 19.4 · Campaign controls

Open [Game](../screenshots/phase19-settings.jpg) with F10. Three manual slots and a dedicated autosave are under `user://saves/`. Loading or replacing a manual slot requires confirmation. Autosaves default to off. Monthly writes occur on the first of the month and yearly writes on January 1. Local files and observer controls are unavailable while connected to a multiplayer host.

Display preferences and autosave frequency persist in `user://meridian.cfg`. The scaling list keeps at least 1280 × 720 logical pixels available. Observe returns the nation to the AI. Use Play as from a province to take control again. At the end of the campaign the report lists population, output, economic rankings and the selected nation's results. It can be reopened from the menu.

## 19.5 · Reproduction

Build the .NET client and run the full observer check with Godot 4.4.1 .NET.

```sh
dotnet build client
godot --headless --path client --max-fps 5 --audio-driver Dummy -- --campaign-check
```

The check uses the normal speed-five simulation runner and Godot scene, ignores local preferences and network credentials, logs progress by decade and quits on the final report. The frame cap controls rendering. Simulation days still advance individually.

## Verification completed 2026-12-16

The build finished with zero warnings and errors. All 318 release tests passed. Godot ran the full headless observer campaign at speed five from 1999 to 2200-01-01, printed the final report for 199 nations after 73,414 daily ticks and exited cleanly.

Rendered checks under Xvfb covered manual save and reload, monthly autosave, observer mode, settings at 1600 × 900 with 125% scaling, and market and energy tooltips. A shortened fixture exercised a water shortage event and the rendered end report. These checks used software rendering.

The independent ten-year seed 1 benchmark met all seven budgets. A game year averaged 1.572 seconds and monthly snapshot builds averaged 18.746 ms against a 20 ms budget.

### Phase 19
1. Join with F9. Compare the seat name and budget with the other player. Hover the readiness count for the roster.
2. Send a pact and click the recipient's alert. Choose Later to keep the offer, then answer it in Diplomacy.
3. Click the nation name or choose Nation overview from a province. Open the ledger with L and sort each tab.
4. Hover a price in Trade or a generation figure in Energy. Check the units and totals against the panel.
5. Open Game with F10. Save to an empty slot, select monthly autosaves, apply the settings and choose Observe. Advance a month, then load the original slot to resume control.
6. Review the final report and return to the map. Reopen the report from Game.
