@echo off
rem Builds Inputsmith.exe into this folder.
cd /d "%~dp0"
dotnet publish -c Release -o . --nologo
