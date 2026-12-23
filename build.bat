@echo off
REM Build the Avalonia solution.
REM   build.bat           → Debug (default)
REM   build.bat --release → Release
setlocal EnableExtensions
set "ROOT=%~dp0"
set "CONFIG=Debug"

:parse
if "%~1"=="" goto build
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
echo   (default)   Debug build
echo   --release   Release build
echo.
echo For a self-contained Windows executable, use .\publish-win.bat
exit /b 0

:build
echo Building configuration: %CONFIG%
dotnet build "%ROOT%JiMEditor-Avalonia.sln" -c "%CONFIG%"
exit /b %ERRORLEVEL%
