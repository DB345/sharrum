# Meridian 0.1.0-alpha.6.3

Alpha 6.3 playtest · Click an expanded formation to inspect it. With a local army or fleet selected, a crosshair permits an order and a barred cursor blocks it. Hover a land battle for morale, rolls, forces and losses. Allied control reveals land inside allied territory. Shared blocs alone no longer combine wars.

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
