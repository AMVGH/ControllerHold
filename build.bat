@echo off
rem Builds ControllerHold.exe into this folder.
cd /d "%~dp0"
dotnet publish -c Release -o . --nologo
