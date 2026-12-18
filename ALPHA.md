# Meridian 0.1.0-alpha.4

This Windows x64 preview is on chatgpt/meridian-alpha. The development branch remains separate. The game version is independent of simulation milestones and save formats. Increment the final alpha number for each test build.

## From the source ZIP

Extract the entire folder to a short writable path such as C:\Games\Meridian. Run **Play Alpha.cmd**. It downloads the .NET 8 SDK and Godot 4.4.1 .NET from Microsoft and Godot, checks SHA-512 sums, builds the client and imports resources in place. First launch needs internet and several GB of free space. No export templates are required. Keep the console open. If you already have a suitable development setup, run dotnet build client/Meridian.Client.csproj and launch the Godot .NET editor with client/project.godot.

Use **Capture Alpha.cmd** for eleven PNG files in Screens. **Host Alpha.cmd** prepares and starts the private campaign host. You can use 84,183 for Italy and the US. Run Play Alpha again for each player. Select Multiplayer and enter the host address and a different seat code per player. Use a trusted LAN only. Host sessions are temporary and cannot be resumed. See docs/MULTIPLAYER.md.

## From a Windows build artifact

Extract all files together. Run Meridian.exe, Host.cmd or Capture.cmd. No SDK installation is needed with the packaged build.
