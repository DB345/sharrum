# Windows build

## Play
1. Download `Meridian-windows.zip`. Open **Actions → Windows build → latest run → Artifacts**, or ask Claude to attach one.
2. Extract the whole zip. Keep `Meridian.exe`, `Meridian.pck`, `data_Meridian.Client_windows_x86_64` and `content` together.
3. Run `Meridian.exe`. The build is unsigned, so Windows SmartScreen may warn: choose **More info → Run anyway**.

The .NET runtime is bundled, so nothing else needs installing. Saves and settings go to `%APPDATA%\Godot\app_userdata\Project Meridian`. The game uses the OpenGL compatibility renderer, so it runs on most GPUs from the last decade.

## Build
- **CI:** `.github/workflows/windows.yml` builds on every push to `chatgpt/meridian-multiplayer` and on demand (**Run workflow**). It caches Godot and the templates.
- **Locally (Linux):** install the Godot 4.4.1 .NET editor and copy the `windows_*x86_64*` files and `version.txt` from the 4.4.1 .NET export templates into `~/.local/share/godot/export_templates/4.4.1.stable.mono/`. Then run:

```
GODOT=/path/to/Godot_v4.4.1-stable_mono_linux.x86_64 scripts/export_windows.sh
```

The result is `build/Meridian-windows.zip` (about 96 MB). Godot's .NET export needs `client/Meridian.Client.sln`. The client reads `content/` beside the executable when it is present. Otherwise it falls back to the repository's `content/` folder.

## Not yet done
- Code signing, to remove the SmartScreen warning.
- An installer and Start-menu shortcut. The build is a portable zip.
- Testing on real Windows hardware. The build was checked by exporting the same project for Linux and running it headless. Wine could not start in the build container.
