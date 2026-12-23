@echo off
REM Run the Avalonia editor (builds if needed).
REM   run.bat           → Debug (default)
REM   run.bat --release → Release
setlocal EnableExtensions
set "ROOT=%~dp0"
set "CONFIG=Debug"

:parse
if "%~1"=="" goto run
if /I "%~1"=="--release" set "CONFIG=Release" & shift & goto parse
if /I "%~1"=="-cRelease" set "CONFIG=Release" & shift & goto parse
if /I "%~1"=="--configuration=Release" set "CONFIG=Release" & shift & goto parse
if /I "%~1"=="-h" goto help
if /I "%~1"=="--help" goto help
echo Unknown argument: %~1 1>&2
echo Usage: %~nx0 [--release] 1>&2
exit /b 1

:help
echo Usage: %~nx0 [--release]
echo   (default)   Run Debug configuration
echo   --release   Run Release configuration
echo.
echo For a self-contained Windows executable, use .\publish-win.bat
exit /b 0

:run
echo Running configuration: %CONFIG%
dotnet run --project "%ROOT%src\JiMEditor.Avalonia\JiMEditor.Avalonia.csproj" -c "%CONFIG%"
exit /b %ERRORLEVEL%
