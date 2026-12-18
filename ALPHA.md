# Meridian 0.1.0-alpha.6.4

## First month

In a new US game, press **Space** to start time. On February 1 the cabinet asks how to spend your first hundred days. Compare all three responses. Investing in the regions schedules another decision for May. **Review later** returns to the map. The gold Cabinet button shows a dot while a decision is open. Press **F4** to return. If you let the deadline pass, the cabinet implements the last affordable option.

The monthly briefing shows changes since the last report. Click a section to open its panel. **Cabinet → Settings** controls interruptions, sections, history and single-player pauses. Press Space to resume after a deliberate pause. Decisions take priority over other reports. Saved decisions, projects and battle results are separate from the current session's notification history.

## Combat

Select an army and hover visible enemy land forces. Read the forecast with current power, morale, supply, air control and terrain, then right-click to order movement. Forecasts assume neutral rolls and current positions. Hovering a battle previews how your arriving army would affect its line. Click a battle or open **Cabinet → Battles** to compare opposing formations, leaders, rolls, support, casualties and the morale threshold. The bar compares effective power. It does not give odds of victory. Reinforce sends another army if a route is available. Confirming withdrawal pulls your participating armies out. Find results and map links in History.

## Foreign investment

As the US in January 1999, select Passos in Brazil or filter **Cabinet → Investments** for Passos. Review Quantra Systems' rare earths bid. A guarantee costs 85% of the bid on award, returns 30% of concession income and gives priority for 55% of eligible exports. A joint venture costs less and improves relations. Pressure costs influence and hurts relations even on rejection. Host demand comes first. A working route and domestic demand are required for shipments. Compare actual receipts and shipments in Investments. A human host can accept or reject.

## Units and saves

Zoom in to see the remodeled field units, wings and fleets. Click a parked aircraft to inspect its wing. Keep a copy of your previous save and use another slot when saving. Alpha 6.4 reads format 8 and writes format 9. A resumed battle counts personnel casualties from the upgrade onward.

Click an expanded formation to inspect it. With a local army or fleet selected, a crosshair permits an order and a barred cursor blocks it. Hover a land battle for morale, rolls, forces and losses. Allied control reveals land inside allied territory. Shared blocs alone no longer combine wars.

In Army → Wars, demand occupied provinces including capitals. Taking the last province requires a territorial settlement without other terms. Deterrence still applies. In Budget, full upkeep is the minimum slider step to cover all three services at current GDP.

This Windows x64 preview is on chatgpt/meridian-alpha. The development branch remains separate. The game version is independent of simulation milestones and save formats. Increment the final alpha number for each test build.

## From the source ZIP

Extract the entire folder to a short writable path such as C:\Games\Meridian. Run **Play Alpha.cmd**. It downloads the .NET 8 SDK and Godot 4.4.1 .NET from Microsoft and Godot, checks SHA-512 sums, builds the client and imports resources in place. First launch needs internet and several GB of free space. No export templates are required. Keep the console open. If you already have a suitable development setup, run dotnet build client/Meridian.Client.csproj and launch the Godot .NET editor with client/project.godot.

Use **Capture Alpha.cmd** for twelve PNG files in Screens. **Host Alpha.cmd** prepares and starts the private campaign host. You can use 84,183 for Italy and the US. Run Play Alpha again for each player. Select Multiplayer and enter the host address and a different seat code per player. Use a trusted LAN only. Host sessions are temporary and cannot be resumed. See docs/MULTIPLAYER.md.

## From a Windows build artifact

Extract all files together. Run Meridian.exe or Host.cmd. The packaged client excludes the automated mouse tests. Screenshot automation requires the source checkout. The Windows workflow scans the payload with ClamAV before uploading. Treat any browser or antivirus block as unresolved and report it. No SDK installation is needed with the packaged build.

## Campaign models
Start a campaign to open at 4× over your capital. At 3× and above, armies, fleets and air wings use 3D models of their leading class. Zoom out for counters. Use the Unit models setting for still or animated models, or counters only. Click your army to inspect its formation and switch between the model and illustration. Screenshots 8 through 11 show an army on the map, a fleet, an airbase and the sixteen models.

## Country selection
Choose New campaign, drag to pan and use the wheel to zoom. Click land to compare countries. Find capital centers the current selection. World view zooms back out. Search by name and press Enter or click a result for small states. Start campaign commits your choice.

## Global declarations

Select foreign land and choose Diplomacy & war. Use Justify war to build a network, then return when it is ready and attempt to fabricate a claim. You may also declare without a cause at a cost. Review the confirmation before committing. Army → Declare war supports country search. Treaties and truces still apply.
