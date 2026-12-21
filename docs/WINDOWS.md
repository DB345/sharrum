# Portable Windows build

## Alpha 6.8 preview

Use the [integration build](https://github.com/DB345/sharrum/actions/runs/50710381797) on this branch. Extract the full ZIP to a fresh folder. The application uses the same user data directory as 6.7.5. Before testing, copy the saves folder, including chart files, somewhere outside the application data directory. A new save uses format 13. Keep a separate slot for any campaign you want to reopen in 6.7.5.

For multiplayer, use the included host, a fresh named slot and identical content on each machine. Preserve old host slots for the original build.

## Play

1. For a stable release, choose the Windows x64 artifact for the verified version in [Actions](https://github.com/DB345/sharrum/actions/workflows/windows.yml). The similarly named development upload is a candidate that precedes the campaign tests. GitHub may require sign-in and removes expired artifacts.
2. Extract the whole archive. Keep `Meridian.exe`, `Meridian.pck`, `data_Meridian.Client_windows_x86_64`, `content`, `Host` and `Notices` together. The .NET runtime is bundled.
3. Start `Meridian.exe`. This is a portable, unsigned preview. Stop if a security tool blocks the build. Report the version, checksum and exact warning. The scan covers the unpacked build and export ZIP. The Actions artifact is a repack of that directory and may have a different ZIP checksum.
4. Start a new campaign or copy an older format-12 slot before opening it. The data directory is `%APPDATA%\Godot\app_userdata\Project Meridian`. When moving a manual save include its matching `.charts.json` file to carry the local trend display. A missing or stale history file does not prevent loading the campaign.
5. Use Ctrl+K for departments and F10 for graphics. For multiplayer see [private hosting](MULTIPLAYER.md). Keep each seat code private.

## Build and verification

The Windows workflow in `.github/workflows/windows.yml` runs on selected branch pushes or dispatch. It builds with .NET 8 and Godot 4.4.1 .NET, exports the portable client and host, scans them with ClamAV, runs rendered Linux capture checks and executes supplemental regression tests. See the workflow conditions for diagnostic-only pushes. A successful export alone is insufficient to publish.

On Linux, install the Godot 4.4.1 .NET editor and copy the Windows x86_64 templates and version.txt into `~/.local/share/godot/export_templates/4.4.1.stable.mono/`. Run from a complete checkout with the client solution, assets and content present.

```bash
GODOT=/path/to/Godot_v4.4.1-stable_mono_linux.x86_64 bash scripts/export_windows.sh build/Meridian-windows.zip
bash scripts/scan_windows.sh
unzip -tq build/Meridian-windows.zip
sha256sum build/Meridian-windows.zip
```

The scanner needs Docker and current definitions. The build has no installer or code signature. Native Windows hardware, display scaling, real audio and two-PC networking remain release playtests.
