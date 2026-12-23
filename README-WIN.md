# Build JiMEditor.Avalonia on Windows

Short guide for producing a runnable app / executable on Windows.

## Prerequisites

1. **.NET 9 SDK** — this repo targets `net9.0`. Older SDKs are not enough; `dotnet build` fails with `NETSDK1045` until 9.x is installed.
2. Clone this repo. Tile and token images are included in `src/JiMEditor/Assets`.
3. VS Code / Cursor: install the **C# Dev Kit** (or **C#**) extension so Run/Debug and tasks work.

### Install .NET 9 SDK (Windows)

Check what you have:

```powershell
dotnet --list-sdks
dotnet --version    # should report 9.x after install
```

**Option A — winget:**

```powershell
winget install Microsoft.DotNet.SDK.9
```

**Option B — Official installer:** download **.NET SDK 9.0** for Windows from [dotnet.microsoft.com/download/dotnet/9.0](https://dotnet.microsoft.com/download/dotnet/9.0) and run the installer.

You can keep older SDKs installed; multiple versions coexist. Open a **new terminal** after installing.

## Quick start

Open a terminal in the repo root. Command Prompt (`cmd`) and PowerShell both work; type the leading `.\` in either one.

| To | Run |
|----|-----|
| Check that it compiles | `.\build.bat` |
| Build and open the editor | `.\run.bat` |
| Make a standalone `.exe` to share | `.\publish-win.bat` |

`build.bat` only compiles. It does not open the editor, and a successful run ends with `Build succeeded.`

Build output goes to `bin\Debug\` or `bin\Release\` at the top of the repo.

## Visual Studio Code

1. Open the `JiMEditor` folder (File → Open Folder).
2. Restore + build:
   - **Terminal → Run Build Task…** and choose `build-avalonia`, **or**
   - In the integrated terminal:

```powershell
dotnet restore JiMEditor.sln
dotnet build JiMEditor.sln -c Debug
dotnet build JiMEditor.sln -c Release
```

3. Run / debug: **Run and Debug** → select **JiMEditor.Avalonia** → Start (`F5`).  
   That uses `.vscode/launch.json` (builds first via the `build-avalonia` task).

4. Or run without the debugger:

```powershell
dotnet run --project src\JiMEditor\JiMEditor.csproj
dotnet run --project src\JiMEditor\JiMEditor.csproj -c Release
```

Convenience scripts (from repo root), matching the Mac `build.sh` / `run.sh` flags:

```powershell
.\build.bat              # Debug (default)
.\build.bat --release    # Release
.\run.bat
.\run.bat --release
```

Cross-publish a Mac build from Windows:

```powershell
.\publish-mac.ps1              # osx-arm64
.\publish-mac.ps1 -Rid osx-x64
```

That produces a folder you can copy to a Mac for smoke testing; see [README-MAC.md](README-MAC.md).

### Publish a Windows executable

Creates a **self-contained single-file** Release exe you can copy elsewhere (the .NET runtime is inside the exe). You do **not** need `.\build.bat --release` first; publish builds Release as part of the command.

The old WPF `JiME.exe` folder was small because Windows already had .NET Framework. This Avalonia app targets .NET 9, which is **not** preinstalled, so a normal publish dumps ~200 runtime files beside the exe. Single-file publish packs those into one exe (larger than the old 45 MB WPF exe, but one file for users).

The shipped filename is **`Your Journey Editor v{version}.exe`**, using `Utils.appVersion` from `src/JiMEditor/JiME/Common/Common.cs` (same source as the Mac `.app` name). Example: `"0.51"` → `Your Journey Editor v0.51.exe`.

```powershell
.\publish-win.bat              # single-file, this PC's arch (usually win-x64)
.\publish-win.bat win-x64      # Intel/AMD 64-bit (most Windows PCs)
.\publish-win.bat win-arm64    # ARM / Snapdragon / Copilot+ PCs
.\publish-win.bat --folder     # exploded layout (runtime files beside the exe)
```

| RID | Who it's for | Output |
|-----|----------------|--------|
| `win-x64` (typical default) | Intel and AMD PCs | `bin\Release\Your Journey Editor v{version}.exe` |
| `win-arm64` | Snapdragon / Copilot+ Windows | `bin\Release\Your Journey Editor v{version} ARM64.exe` |

With `--folder`, the output goes to `bin\Release\win-x64\publish\` or `bin\Release\win-arm64\publish\`.

`win-x64` is **not** Intel-only — AMD is the same architecture. You only need `win-arm64` for ARM Windows devices. An x64 build usually still runs on ARM Windows via emulation.

Ship / zip the `.exe` from `bin\Release\`. First launch may extract native libraries under `%TEMP%\.net` (normal for single-file).

Equivalent:

```powershell
dotnet publish src\JiMEditor\JiMEditor.csproj -c Release -r win-x64 --self-contained true -p:UseAppHost=true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false
```

Framework-dependent (smaller; requires .NET 9 Desktop runtime on the target machine):

```powershell
dotnet publish src\JiMEditor\JiMEditor.csproj -c Release -r win-x64 --self-contained false
```

## Cursor (Windows)

Yes — you can build from Cursor the same way as VS Code. Cursor is VS Code–compatible and already picks up this repo’s `.vscode/tasks.json` and `.vscode/launch.json`.

**No extra scripts are required** for Cursor. Use either:

1. **Same as VS Code:** Run Build Task / `F5` / integrated terminal `dotnet` commands above.
2. **Agent / AI chat:** ask it to run `dotnet build` or `dotnet publish` in the terminal (it can execute those commands for you).
3. **Optional convenience:** keep using `build.bat` / `run.bat` from a Cursor terminal; they are not Cursor-specific.

If tasks or debug do not appear, open the **JiMEditor** folder as the workspace root (not only the parent multi-root folder without this repo selected), and ensure the C# extension is enabled in Cursor.
