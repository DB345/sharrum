@echo off
setlocal
cd /d "%~dp0"
if not exist Meridian.exe cd ..
if not exist Screens mkdir Screens
call :shot 01-Menu --capture-menu || goto fail
call :shot 02-Nations --capture-picker || goto fail
call :shot 03-World --observer || goto fail
call :shot 04-Province --nation 84 --capture-capital --zoom 2 || goto fail
call :shot 05-Army --nation 183 --select-army -1 --capture-army --capture-capital --zoom 2 || goto fail
start "" Screens
exit /b
:shot
if exist Meridian.exe (
 start "" /wait Meridian.exe --resolution 1600x900 -- --screenshot "%CD%\Screens\%1.png" --quit-after-frames 20 %2 %3 %4 %5 %6 %7 %8 %9
) else (
 "%GODOT%" --path client --resolution 1600x900 -- --screenshot "%CD%\Screens\%1.png" --quit-after-frames 20 %2 %3 %4 %5 %6 %7 %8 %9
)
if not exist "Screens\%1.png" exit /b 1
exit /b 0
:fail
echo Capture failed.
pause
exit /b 1
