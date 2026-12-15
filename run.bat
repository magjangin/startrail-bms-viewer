@echo off
cd /d "%~dp0"
if exist "publish\StartrailBmsViewer.exe" (
    start "" "publish\StartrailBmsViewer.exe"
) else if exist "bin\Release\net10.0\StartrailBmsViewer.exe" (
    start "" "bin\Release\net10.0\StartrailBmsViewer.exe"
) else (
    dotnet run --project "StartrailBmsViewer.csproj" -c Release
)
