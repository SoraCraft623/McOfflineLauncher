@echo off
chcp 65001 >nul
echo [McOfflineLauncher] Publishing standalone Windows ARM64 single-file executable...
dotnet publish "%~dp0McOfflineLauncher\McOfflineLauncher.csproj" -c Release -r win-arm64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true
if %ERRORLEVEL% NEQ 0 (
    echo Build failed! Make sure .NET 10 SDK is installed.
    pause
    exit /b %ERRORLEVEL%
)
echo.
echo Output: %~dp0McOfflineLauncher\bin\Release\net10.0-windows\win-arm64\publish\McOfflineLauncher.exe
pause
