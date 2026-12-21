# Meridian 0.1.0-alpha.6.8

## Alpha 6.8 integration preview

Start a **new campaign** to see the revised 1999 armed forces. The United States starts with the largest navy and air force, and China with the largest army. Compare military budgets and mobilization, then watch how supply, blockades, allies and war goals influence peace offers. The council can condemn new aggression. A single month of falling output no longer triggers a recession.

**Keep a backup of your 6.7.5 saves outside the game before testing.** Single-player campaigns upgrade on the next save. Choose a separate slot and check autosave first. Version 6.7.5 cannot read the new format 13. Existing forces stay in place on load. Begin a fresh multiplayer campaign with the included host and matching 6.8 clients.

## Camera preview

Scroll over the location you want to keep in view. The wheel eases in and out on both the country picker and the campaign map. WASD and the arrow keys accelerate and brake over a short interval. Dragging stays direct. Compare the same campaign and settings with 6.7.4, including a pan across the Pacific.

## Surfaces and motion in changing weather

Open a formation or coastal city in 3D and choose **Expand**. Drag horizontally to turn and vertically to change elevation. Use the wheel to zoom and double-click to reset. F7 toggles seasonal surfaces in the underlying inspector. Reopen an expanded view to refresh its snapshot. Wet ground reflects local seasonal moisture. Snow collects on upward-facing equipment and roofs. City streets and traffic are illustrative.

Campaign pause freezes the military map animation clock. The inspector can still demonstrate the selected activity. Turn off model animation in F10 for a still view.

## Materials and movement preview

Try **High** in F10, select a visible marching army and choose **Expand**. Look at cloth and optics, follow an individual tread or change the angle on an armored vehicle. An enlarged view animates the activity captured when you opened it. Close and reopen to update the selection. The motion is illustrative. The frequency of effects does not count shots or casualties.

Select a coastal capital and cycle F6 to compare the waterfront by day and night. F10's still model setting stops automatic movement in the studies. Turning off war effects suppresses muzzle light and smoke. On small screens the interface can scale down to fit. Try 1366 × 768 or larger for reading long lists.

## Models and cities preview

Select a visible province or one of your armies and choose **Expand** for a larger 3D study. Drag horizontally and scroll to zoom. Close the study to return to the campaign. It shows the selection when you opened it and leaves the campaign clock alone. Pause first if you want time to stand still.

With cities enabled, provinces start in 3D. **Artwork** returns to the older illustrations. Try Rome, Tokyo, Cairo and Washington. Press F6 to cycle daylight, local night and global night. The portraits are illustrative neighborhoods informed by province data. Buildings, roads, moored ships and other street details do not identify individual assets or orders. The marker counter remains the source for formation strength.

## Political map

Open Political over western Europe to compare royal blue France, green Italy and Atlantic blue Portugal. Check the dark and light boundary strokes at several zoom levels. Select High in F10 and zoom in on a formation for the new models. The military counter still carries the actual strength. These are representative designs for the simulated classes.

This preview branches from Alpha 6.7 and retains its simulation and saves. Make a separate save while evaluating it.

## Exploring Alpha 6.7

Use **Find** or **Ctrl+K** to open a department or map mode. Try “mobilization”, “debt” or “navy”. The lower bar opens factories, treasury, readiness, businesses and intelligence directly. Click the national indicators to inspect their source departments. F2 → Fiscal policy manages reserves and program choices. Use Treasury for interest, credit and tax composition and F for spending.

F10 → Formations switches between counters, combined still or animated models, and models only. At strategic scale counters remain for orientation. An edge in national color identifies the owner. The number counts units, ships or squadrons. The green bar measures strength and the blue bar measures land morale. A warning marks supply below half. A chevron indicates movement or retreat. A plus sign shows additional formations. Select the stack to expand it.

Low disables moving water, model and weather defaults. Medium adds cities and still models. High adds weather and field detail. Ultra increases terrain shading and animation sampling. Adjust the individual controls after choosing a preset, then apply settings. Commercial and urban detail is illustrative. Ocean shading follows smoothed Natural Earth depth contours and is unsuitable for navigation. Freight lights on major transport links and pulses in Trade are decorative. Select Medium or Low to turn them off.

## Pacific navigation

Drag the campaign map or hold A/D or the left/right arrows to pan across the date line. Center the Pacific to keep East Asia and North America visible together. The map repeats east and west. The north and south edges stay fixed.

## National management in 6.6

Open F4 → Briefing. The three new views show only your own government. Hover over the headline figures and orders for details. Financial amounts are billions of 1999 US dollars.

- **Factories** opens on the lowest demand coverage. Select a sector to see its inputs and costed expansion options. Click an upstream factory to follow the chain. Adding capacity will not resolve a power or worker shortage.
- **Readiness** connects service effectiveness to stock coverage, replacement needs, overseas lift and mobilization costs. Follow the producer button to expand the corresponding military industry.
- **Treasury** shows recent balances, inflation and debt, credit terms and monthly ledger movements. Change the policy rate or transfer percentage points between tax sources. Use F for spending and the overall tax rate. Monetary financing can increase inflation. Review creditor consequences before restructuring.
- Zoom in on your capital in Economy or Supply to see a national summary. Projects are national, with no invented local sites.

Keep backups of earlier saves. Format 12 initializes new accounts from the existing economy. Use matching builds on all multiplayer seats. Treasury displays up to 36 observed months. Select Economic trends for GDP growth, population, industrial employment and gross output. Manual single-player saves store the chart cache in a matching .meridian.charts.json file. Copy both files when moving a save. A missing or mismatched chart file starts a fresh series. Automatic saves and multiplayer continue to use session charts. Initial inflation uses policy targets. Loan offers have accept and decline options only.

## Try the Gulf crisis

**F2** opens World. **F4** opens the national office. **Space** controls time. Crisis popups and pauses can be changed separately in **F4 → Settings**. Contact pauses apply to new land battles.

1. As the United States, select Iran, open Diplomacy & war and review the cost of declaring war. Start time. A war involving Iran has a 68% initial risk of a Gulf supply event. This is a gameplay setting. The same save and the same orders replay the same roll.
2. An oil shock, an Iranian export ban and a Strait of Hormuz closure are separate outcomes. The last one also reroutes shipping. Look for a ring on the affected region. In **World → Supply**, compare the world oil price and available supply with the share of your own demand going unmet. Prices and delivered quantities update at the monthly market clearing.
3. Choose either reserve releases or rationing for this event. A release can meet up to 32% of monthly demand until the stockpile runs out. Rationing curbs final demand by 18% and costs two legitimacy. Either option can be combined with a summit. Three pledges trigger early recovery. The first oil emergency fixes each country's initial stocks at 1.5 months of demand.
4. As Iran at war, use **Suspend exports** on the watchlist or **Halt exports** during a shock. **Close passage** requires control of a relevant province. The restriction can hurt your own trade. **Restore access** starts recovery. AI governments check that some foreign trade would remain possible before closing a passage.
5. After the emergency, **Fiscal policy → Rebuild oil reserves** places recurring bids. Civilian and industrial demand comes first. Delivered barrels go into storage and appear in next month's program spending. Bids stop at the target or when cancelled. During a new oil emergency, purchases pause.

Other risks include Taiwan's chip exports, Black Sea grain, Russian gas, Chilean lithium, Chinese rare earths, Saudi oil, Suez traffic, widespread harvest failures and frozen trade credit. Each event requires a matching conflict or sufficient economic stress. The model limits concurrent crises to three, with a cooldown after recovery.

## Your national program

| World tab | What to try |
| --- | --- |
| Forces | Select armies, pick a destination on the map, then return to send the group. Queue another province after the first. The group waits for survivors and control before advancing. A manual order detaches one army. Overseas movement uses available transports. |
| Forces | Compare land, air and naval effectiveness. Prioritize fuel, ammunition, armor, aircraft parts or missiles. Conserve lowers consumption and withdraws earlier. Press attack costs more supplies. |
| Cabinet | Appoint a minister, propose legislation and whip votes before the decision. Support depends on factions, legitimacy and war exhaustion. Hold one time-limited law at a time. Elections reopen appointments. Select civil or military administration for disputed territory. |
| Fiscal policy | Compare the monthly budget with cash movement. Change rates, taxes or borrowing. Keep funds available for outstanding bond maturities. |
| Build | Select controlled land, choose **Survey**, then choose a project. Use state funding or share the up-front cost with an eligible firm. Compare recurring payments with jobs, industry, transport and research. |
| Talks | Select a foreign province or a country from the dropdown. Pair a treaty with a grant or loan and check the offer. A human partner must accept. A short payment at maturity harms relations. |
| Goals | Make a five-year promise. Reaching the target earns legitimacy and missing the deadline costs it. Compare the next research results and change branch priorities. |

## First month

In a new US game, press **Space** to start time. On February 1 the cabinet asks how to spend your first hundred days. Compare all three responses. Investing in the regions schedules another decision for May. **Review later** returns to the map. The gold Cabinet button shows a dot while a decision is open. Press **F4** to return. If you let the deadline pass, the cabinet implements the last affordable option.

The monthly briefing shows changes since the last report. Click a section to open its panel. **Cabinet → Settings** controls interruptions, sections, history and single-player pauses. Press Space to resume after a deliberate pause. Decisions take priority over other reports. Saved decisions, projects and battle results are separate from the current session's notification history.

## Combat

Select an army and hover visible enemy land forces. Read the forecast with current power, morale, supply, air control and terrain, then right-click to order movement. Forecasts assume neutral rolls and current positions. Hovering a battle previews how your arriving army would affect its line. Click a battle or open **Cabinet → Battles** to compare opposing formations, leaders, rolls, support, casualties and the morale threshold. The bar compares effective power. It does not give odds of victory. Reinforce sends another army if a route is available. Confirming withdrawal pulls your participating armies out. Find results and map links in History.

## Foreign investment

As the US in January 1999, select Passos in Brazil or filter **Cabinet → Investments** for Passos. Review Quantra Systems' rare earths bid. A guarantee costs 85% of the bid on award, returns 30% of concession income and gives priority for 55% of eligible exports. A joint venture costs less and improves relations. Pressure costs influence and hurts relations even on rejection. Host demand comes first. A working route and domestic demand are required for shipments. Compare actual receipts and shipments in Investments. A human host can accept or reject.

## Units and saves

Zoom in to see the remodeled field units, wings and fleets. Click a parked aircraft to inspect its wing. Keep a copy of your previous save and use another slot when saving. Earlier Alpha 6.7 builds wrote save format 12. Archive your format 10 and 11 saves before migration. Older campaigns begin without active world supply restrictions or new ministerial orders.

Click an expanded formation to inspect it. With a local army or fleet selected, a crosshair permits an order and a barred cursor blocks it. Hover a land battle for morale, rolls, forces and losses. Allied control reveals land inside allied territory. Shared blocs alone no longer combine wars.

In Army → Wars, demand occupied provinces including capitals. Taking the last province requires a territorial settlement without other terms. Deterrence still applies. In Budget, full upkeep is the minimum slider step to cover all three services at current GDP.

The 6.7 presentation work was developed on chatgpt/alpha-6.7-visual-overhaul. The Windows package is an unsigned alpha for playtesting.

## From the source ZIP

Extract the entire folder to a short writable path such as C:\Games\Meridian. Run **Play Alpha.cmd**. It downloads the .NET 8 SDK and Godot 4.4.1 .NET from Microsoft and Godot, checks SHA-512 sums, builds the client and imports resources in place. First launch needs internet and several GB of free space. No export templates are required. Keep the console open. If you already have a suitable development setup, run dotnet build client/Meridian.Client.csproj and launch the Godot .NET editor with client/project.godot.

Use **Capture Alpha.cmd** for twelve PNG files in Screens. **Host Alpha.cmd** prepares and starts the private campaign host. You can use 84,183 for Italy and the US. Run Play Alpha again for each player. Select Multiplayer and enter the host address and a different seat code per player. Use a trusted LAN only. A named host slot can resume with the original seats. Blank slots are temporary. See docs/MULTIPLAYER.md.

## From a Windows build artifact

Extract all files together. Run Meridian.exe or Host.cmd. The packaged client excludes the automated mouse tests. Screenshot automation requires the source checkout. The Windows workflow scans the payload with ClamAV before uploading. Treat any browser or antivirus block as unresolved and report it. No SDK installation is needed with the packaged build.

## Campaign models
Start a campaign to open at 4× over your capital. At 3× and above, armies, fleets and air wings use 3D models of their leading class. Zoom out for counters. Use F10 → Formations for animated or still models with counters, models alone at close zoom or counters only. Click your army to inspect its formation and switch between the model and illustration. Screenshots 8 through 11 show an army on the map, a fleet, an airbase and the sixteen models.

## Country selection
Choose New campaign, drag to pan and use the wheel to zoom. Click land to compare countries. Find capital centers the current selection. World view zooms back out. Search by name and press Enter or click a result for small states. Start campaign commits your choice.

## Global declarations

Select foreign land and choose Diplomacy & war. Use Justify war to build a network, then return when it is ready and attempt to fabricate a claim. You may also declare without a cause at a cost. Review the confirmation before committing. Army → Declare war supports country search. Treaties and truces still apply.
