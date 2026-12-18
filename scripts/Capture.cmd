@echo off
setlocal
cd /d "%~dp0"
if not exist Meridian.exe cd ..
if not exist Screens mkdir Screens
call :shot 01-Menu --capture-menu || goto fail
call :shot 02-Nations --capture-picker || goto fail
call :shot 03-World --observer || goto fail
call :shot 04-Province --nation 84 --capture-capital --zoom 2 || goto fail
call :shot 05-Army --nation 183 --select-army -1 --capture-army --zoom 7 || goto fail
call :shot 06-Atlas --observer --center 12.5 43 --zoom 4 || goto fail
call :shot 07-Terrain --observer --center 11 46 --zoom 5 --mapmode terrain || goto fail
call :shot 08-Formation --nation 84 --capture-formation --zoom 10 || goto fail
call :shot 09-Fleet --nation 183 --capture-sea --zoom 7 || goto fail
call :shot 10-Air --nation 183 --capture-air --zoom 10 || goto fail
call :shot 11-Models --observer --unit-gallery --gallery-page pieces || goto fail
call :shot 12-Launch --capture-picker --capture-launch || goto fail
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
