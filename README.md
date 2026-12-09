# OneNote Pen Wheel

OneNote Pen Wheel is a Windows x64 utility for switching between up to eight pens and highlighters in desktop OneNote. Open it at your pen tip with a barrel-button double-tap or at a saved position with **Ctrl+Alt+F10**.

## Install

Download the Windows x64 setup executable from [Releases](https://github.com/Tekknoman/OneNote-Pen-Wheel/releases). It installs for your Windows account, adds a Start menu shortcut, and includes the .NET runtime. Open **OneNote Pen Wheel** from Start. To uninstall it, use **Settings → Apps → Installed apps**.

If you previously installed the Start menu shortcut or watcher with `Setup-OneNotePenWheel.ps1`, run that script with `-Uninstall` before using the installer. This removes the old shortcuts.

## Build from source

Install the .NET 8 SDK or a compatible newer SDK, then publish from the repository root.

```powershell
dotnet publish source/OneNotePenWheel.csproj -c Release -r win-x64 --self-contained false -p:DebugType=None -o app
```

The published files go into `app/`. Keep the executable, DLL, and JSON files together. The computer running the app needs the .NET 8 Desktop Runtime for Windows x64. [Download .NET 8](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)

## Use the wheel

Start OneNote Pen Wheel, then bring desktop OneNote to the foreground and open the **Draw** tab. If you built from source, run `app\OneNotePenWheel.exe`.

- **Pen.** Hold the barrel button and double-tap. The wheel uses the second contact position when the digitizer reports it and falls back to the Windows cursor position. The gesture requires a pen that reports its barrel button through Windows Raw Input.
- **Keyboard.** Press **Ctrl+Alt+F10**. Drag the center grip to save a position for future keyboard launches.
- **Toolbar.** Use **Undo**, **Redo**, **Stroke eraser** for whole strokes, or **Point eraser** for precision. If automatic eraser selection fails and the OneNote eraser menu opens, choose the mode there.

## Start menu and automatic launch for source builds

After publishing, keep the project folder in place and run setup from its root.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Setup-OneNotePenWheel.ps1
```

Setup adds a **OneNote Pen Wheel** Start menu shortcut and a sign-in watcher that launches the wheel when desktop OneNote opens. Setup also starts the watcher for the current session.

To remove both shortcuts, rerun the setup command with `-Uninstall`. To remove the app, choose **Quit** in the tray and delete the extracted folder. To clear the saved wheel position, use **Reset wheel position** in the tray menu.

## Build the installer

Install Inno Setup 6.7 and make `ISCC.exe` available on your PATH, or pass its full path with `-Compiler`. Set the version to match the Git tag without the leading `v`.

```powershell
.\installer\Build-Installer.ps1 -Version 0.1.0
```

The installer is written to `artifacts/installer/`.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| The wheel reports no pens | Bring desktop OneNote to the foreground and open the **Draw** tab. The app recognizes English and common German pen and highlighter labels. |
| The pen gesture does not open the wheel | Try **Ctrl+Alt+F10** to check whether the wheel opens with the keyboard. The pen must report its barrel button through Windows Raw Input. |
| The wheel opens slowly | Choose **Copy last wheel timing** in the tray to see whether the pen list was prepared in the background and how long capture and drawing took. |
| The wheel appears away from the tap | Choose **Copy last pen placement** in the tray after a pen launch to compare the recorded tap position with the final grip position. |
| MSBuild reports a locked executable | Choose **Quit** in the tray before rebuilding. To compile into a separate folder, use `dotnet build --artifacts-path artifacts`. |

## Project layout

| Path | Purpose |
| --- | --- |
| `OneNotePenWheel.sln` | Visual Studio solution |
| `source/` | C# project, pen input, OneNote integration, and wheel UI |
| `installer/` | Inno Setup installer definition |
| `Setup-OneNotePenWheel.ps1` | Optional Start menu and automatic launch setup |
| `app/` | Local publish output, ignored by Git |

Based on the original project by greenteaherb298-maker. [Upstream base commit](https://github.com/greenteaherb298-maker/OneNote-Pen-Wheel/commit/cd03a74bc014afa89582fc4488ad7dfbf129d64f) · [MIT License](LICENSE)
