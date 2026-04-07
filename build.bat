@echo off
echo ============================================
echo  ChartSnap Build Script
echo ============================================
echo.

echo [1/2] Building Release...
dotnet publish ChartSnap\ChartSnap.csproj -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if errorlevel 1 (
    echo BUILD FAILED
    pause
    exit /b 1
)

echo.
echo [2/2] Build complete!
echo.
echo Portable EXE: publish\ChartSnap.exe
echo.
echo To create installer, install Inno Setup and run:
echo   "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer.iss
echo.
pause
