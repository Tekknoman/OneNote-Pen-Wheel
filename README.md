# OneNote Pen Wheel

OneNote Pen Wheel is a Windows x64 utility for switching between up to eight pens and highlighters in desktop OneNote. It is based on the [original project](https://github.com/greenteaherb298-maker/OneNote-Pen-Wheel) by greenteaherb298-maker and distributed under the [MIT License](LICENSE).

## Build and run

Install the .NET 8 SDK or a compatible newer SDK. From the repository root:

```powershell
dotnet publish source/OneNotePenWheel.csproj -c Release -r win-x64 --self-contained false -p:DebugType=None -o app
```

Run `app\OneNotePenWheel.exe`, then bring desktop OneNote to the foreground and open its **Draw** tab. A framework-dependent build requires the .NET 8 Desktop Runtime on the machine running it.

- Hold the pen barrel button and double-tap to open the wheel at the second contact. This requires a pen that reports the barrel button through Windows Raw Input.
- Press **Ctrl+Alt+F10** to open the wheel at its saved position. Drag the center grip to move it.
- Use the toolbar for Undo, Redo, and the stroke and point erasers.
- Use **Copy last wheel timing** in the system tray to see whether the pen list was prepared in the background and how long capture and drawing took.

To add the Start menu shortcut and enable automatic launch, run `Setup-OneNotePenWheel.ps1` after publishing. See [the Windows package notes](README.txt) for setup and troubleshooting.
