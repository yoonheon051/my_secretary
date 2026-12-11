@echo off
rem Desktop mascot launcher: starts my_secretary.exe (C# / WPF) from this folder.
cd /d "%~dp0"

if exist "%~dp0my_secretary.exe" (
    start "" "%~dp0my_secretary.exe" %*
    exit /b
)

echo my_secretary.exe was not found in this folder.
echo Download it from https://github.com/yoonheon051/my_secretary/releases/tag/app
echo and put it next to this file (the folder that has "characters").
pause
