@echo off
rem Double-click to publish AzrngTools as a trimmed self-contained single-file exe into dist-trim.
rem IL trimming strips unused .NET base class library code: exe shrinks from ~140MB to ~76MB.
rem Reflection-heavy assemblies are kept whole via AzrngTools\Roots.xml (TrimmerRootDescriptor).
rem Keep this file ASCII-only: cmd.exe parses batch files in the ANSI code page,
rem UTF-8 Chinese comments/echo lines get corrupted and break the script.
chcp 65001 >nul
setlocal
cd /d "%~dp0"

set "PROJECT=AzrngTools\AzrngTools.csproj"
set "DIST_DIR=%~dp0dist-trim"

echo ==============================================
echo   AzrngTools trimmed single-file publish
echo   Output: %DIST_DIR%
echo ==============================================

if exist "%DIST_DIR%" (
    echo Cleaning old output...
    rd /s /q "%DIST_DIR%"
)

rem Release config in csproj already sets SelfContained + PublishSingleFile.
rem PublishTrimmed is passed here only, so the regular stable publish stays untrimmed.
dotnet publish "%PROJECT%" ^
    -c Release ^
    -r win-x64 ^
    -o "%DIST_DIR%" ^
    -p:PublishTrimmed=true ^
    --ignore-failed-sources
set "EXIT_CODE=%ERRORLEVEL%"

rem DebugType=None in csproj already skips pdb; this is just a safety net
if exist "%DIST_DIR%\*.pdb" del /q "%DIST_DIR%\*.pdb"

if not "%EXIT_CODE%"=="0" (
    echo.
    echo [FAIL] Publish failed, exit code: %ERRORLEVEL%
) else (
    echo.
    echo [OK] Published to %DIST_DIR%
)

pause
exit /b %EXIT_CODE%
