@echo off
setlocal
cd /d "%~dp0"
if not exist "Host\Meridian.Headless.exe" cd ../
echo Meridian private campaign. Use only on a trusted network.
echo Find nation IDs under New campaign. Enter two to eight IDs, e.g. 183,1.
echo Leave the address blank for same-PC testing or enter this PC's private LAN IPv4.
echo A named slot autosaves and resumes with the same IDs in the same order.
echo Blank starts a temporary session. Keep this window open while playing.
set "MERIDIAN_SLOT="
set /p "MERIDIAN_SLOT=Save slot (letters and numbers, optional): "
set "SEATS="
set "LAN="
set /p "SEATS=Nation IDs: "
set /p "LAN=Local IPv4: "
powershell.exe -NoProfile -Command "$s=$env:SEATS -replace ' ',''; $ip=$env:LAN; if (!$ip) {$ip='127.0.0.1'}; if ($s -notmatch '^[0-9]+(,[0-9]+){1,7}$' -or $ip -notmatch '^(127\.|10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)[0-9.]+$') {Write-Error 'Check the list and local IP'; exit 1}; & '.\Host\Meridian.Headless.exe' --host $s $ip"
pause
