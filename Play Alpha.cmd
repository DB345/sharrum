@echo off
setlocal
cd /d "%~dp0"
echo Project Meridian 0.1.0-alpha.6.5  -  Windows x64
echo First launch downloads .NET 8 and Godot 4.4.1 .NET into the local build folder.
echo No administrator access is needed. Keep this folder together.
if not exist "content\map_geometry.bin.gz" goto fail
if not exist "build\tools" mkdir "build\tools"
set "DOTNET_ROOT=%CD%\build\tools\dotnet"
set "PATH=%DOTNET_ROOT%;%PATH%"
set "GODOT=%CD%\build\tools\Godot_v4.4.1-stable_mono_win64\Godot_v4.4.1-stable_mono_win64_console.exe"
if not exist "%DOTNET_ROOT%\dotnet.exe" (
 powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; $meta=Invoke-RestMethod 'https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/8.0/releases.json'; $sdk=$meta.releases.sdk | Where-Object version -eq $meta.'latest-sdk' | Select-Object -First 1; $pkg=$sdk.files | Where-Object { $_.rid -eq 'win-x64' -and $_.url.EndsWith('.zip') } | Select-Object -First 1; if (!$pkg -or ([uri]$pkg.url).Host -ne 'builds.dotnet.microsoft.com') { throw 'Could not locate official SDK' }; Invoke-WebRequest -UseBasicParsing $pkg.url -OutFile build/tools/sdk.zip; if ((Get-FileHash build/tools/sdk.zip -Algorithm SHA512).Hash -ne $pkg.hash) { throw 'SDK checksum mismatch' }; Expand-Archive build/tools/sdk.zip $env:DOTNET_ROOT -Force"
 if errorlevel 1 goto fail
)
if not exist "%GODOT%" (
 powershell.exe -NoProfile -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; $base='https://github.com/godotengine/godot-builds/releases/download/4.4.1-stable/'; $file='Godot_v4.4.1-stable_mono_win64.zip'; Invoke-WebRequest -UseBasicParsing ($base+$file) -OutFile build/tools/godot.zip; $hash=(Get-FileHash build/tools/godot.zip -Algorithm SHA512).Hash; Invoke-WebRequest -UseBasicParsing ($base+'SHA512-SUMS.txt') -OutFile build/tools/checksums.txt; $sums=Get-Content build/tools/checksums.txt -Raw; if ($sums -notmatch ($hash+'\s+\*?'+[regex]::Escape($file))) { throw 'Godot checksum mismatch' }; Expand-Archive build/tools/godot.zip build/tools -Force"
 if errorlevel 1 goto fail
)
dotnet build client\Meridian.Client.csproj --nologo || goto fail
"%GODOT%" --headless --path client --import || goto fail
if /i "%~1"=="capture" (
 dotnet build client\Meridian.Client.csproj -p:MeridianUiTests=true --nologo || goto fail
 call scripts\Capture.cmd
 exit /b
)
if /i "%~1"=="host" (
 dotnet publish src\Meridian.Headless -c Release -r win-x64 --self-contained true -o Host || goto fail
 call scripts\Host.cmd
 exit /b
)
"%GODOT%" --path client
if errorlevel 1 goto fail
exit /b 0
:fail
echo Launch failed. Check the first error above and confirm you extracted the complete source ZIP.
pause
exit /b 1
