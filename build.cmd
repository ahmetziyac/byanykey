@echo off
rem Builds HizliSS.exe (single file) and copies it next to this script.
rem Publishing straight into this folder is not possible: the SDK excludes everything
rem under the publish folder from compilation, and this folder contains the sources.
setlocal
dotnet publish src\HizliSS.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
if errorlevel 1 exit /b 1
copy /y publish\HizliSS.exe . >nul
echo Ready: %CD%\HizliSS.exe
