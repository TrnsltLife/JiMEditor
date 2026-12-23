@echo off
REM Self-contained Release publish for Windows (includes the .NET runtime).
REM   publish-win.bat              -> single-file exe for this PC's arch
REM   publish-win.bat win-x64      -> Intel/AMD 64-bit (most Windows PCs)
REM   publish-win.bat win-arm64    -> ARM 64-bit (Snapdragon / Copilot+ PCs)
REM   publish-win.bat --folder     -> exploded folder (runtime files beside the exe)
REM
REM Output exe: bin\Release\Your Journey Editor v{appVersion}.exe  (ARM64 builds add " ARM64")
REM With --folder the output is bin\Release\win-x64\publish\ (or win-arm64) instead.
REM Version is read from Utils.appVersion in JiME/Common/Common.cs (same as Mac).
setlocal EnableExtensions
set "ROOT=%~dp0"
set "PROJECT=%ROOT%src\JiMEditor\JiMEditor.csproj"
set "COMMON_CS=%ROOT%src\JiMEditor\JiME\Common\Common.cs"
set "APP_BASE_NAME=Your Journey Editor"
set "EXEC_NAME=JiMEditor.Avalonia.exe"
set "RID=win-x64"
if /I "%PROCESSOR_ARCHITECTURE%"=="ARM64" set "RID=win-arm64"
set "SINGLEFILE=1"

:parse
if "%~1"=="" goto publish
if /I "%~1"=="win-x64" set "RID=win-x64" & shift & goto parse
if /I "%~1"=="win-arm64" set "RID=win-arm64" & shift & goto parse
if /I "%~1"=="--folder" set "SINGLEFILE=0" & shift & goto parse
if /I "%~1"=="--no-single-file" set "SINGLEFILE=0" & shift & goto parse
if /I "%~1"=="-h" goto help
if /I "%~1"=="--help" goto help
echo Unknown argument: %~1 1>&2
echo Usage: %~nx0 [win-x64^|win-arm64] [--folder] 1>&2
exit /b 1

:help
echo Usage: %~nx0 [win-x64^|win-arm64] [--folder]
echo   (default)    single-file exe for this PC's architecture
echo   win-x64      Intel/AMD 64-bit (most Windows PCs)
echo   win-arm64    ARM 64-bit (Snapdragon / Copilot+ PCs)
echo   --folder     exploded layout (many runtime files beside the exe)
echo.
echo Output: bin\Release\Your Journey Editor v{appVersion}.exe  ^(ARM64 builds add " ARM64"^)
echo         With --folder: bin\Release\^<rid^>\publish\
exit /b 0

:publish
call :read_app_version
if errorlevel 1 exit /b 1
set "FRIENDLY=%APP_BASE_NAME% v%APP_VERSION%.exe"

if "%RID%"=="win-arm64" set "FRIENDLY=%APP_BASE_NAME% v%APP_VERSION% ARM64.exe"

REM Single-file builds publish to a staging folder, then only the exe is kept.
set "BIN=%ROOT%bin\Release"
if not exist "%BIN%" mkdir "%BIN%"
set "OUT=%BIN%\%RID%\publish"
if "%SINGLEFILE%"=="1" set "OUT=%BIN%\.staging-%RID%"
if exist "%OUT%" (
	echo Cleaning previous publish folder: %OUT%
	rmdir /s /q "%OUT%"
)

if "%SINGLEFILE%"=="1" goto publish_single
echo Publishing configuration: Release  RID: %RID%  (self-contained folder)
dotnet publish "%PROJECT%" -c Release -r "%RID%" --self-contained true -o "%OUT%" -p:UseAppHost=true -p:DebugType=None -p:DebugSymbols=false
if errorlevel 1 exit /b %ERRORLEVEL%
goto rename_exe

:publish_single
echo Publishing configuration: Release  RID: %RID%  (self-contained single-file)
dotnet publish "%PROJECT%" -c Release -r "%RID%" --self-contained true -o "%OUT%" -p:UseAppHost=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false
if errorlevel 1 exit /b %ERRORLEVEL%

:rename_exe
if not exist "%OUT%\%EXEC_NAME%" (
	echo Published exe not found: %OUT%\%EXEC_NAME% 1>&2
	exit /b 1
)
set "DEST=%OUT%"
if "%SINGLEFILE%"=="1" set "DEST=%BIN%"
move /y "%OUT%\%EXEC_NAME%" "%DEST%\%FRIENDLY%" >nul
if errorlevel 1 (
	echo Could not write %DEST%\%FRIENDLY% - close the editor if it is running. 1>&2
	exit /b 1
)
if "%SINGLEFILE%"=="1" rmdir /s /q "%OUT%"
echo Published: %DEST%\%FRIENDLY%
exit /b 0

:read_app_version
set "APP_VERSION="
if not exist "%COMMON_CS%" (
	echo Could not find %COMMON_CS% 1>&2
	exit /b 1
)
for /f "tokens=2 delims==" %%A in ('findstr /c:"string appVersion" "%COMMON_CS%"') do set APP_VERSION=%%A
set APP_VERSION=%APP_VERSION:"=%
set APP_VERSION=%APP_VERSION: =%
set APP_VERSION=%APP_VERSION:;=%
if "%APP_VERSION%"=="" (
	echo Could not read appVersion from %COMMON_CS% 1>&2
	exit /b 1
)
echo App version: %APP_VERSION%
exit /b 0
