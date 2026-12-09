OneNote Pen Wheel - Windows x64

Based on the MIT-licensed OneNote-Pen-Wheel project by greenteaherb298-maker.
Base commit: cd03a74bc014afa89582fc4488ad7dfbf129d64f
https://github.com/greenteaherb298-maker/OneNote-Pen-Wheel/commit/cd03a74bc014afa89582fc4488ad7dfbf129d64f

Run
1. Install the Microsoft .NET 8 Desktop Runtime for Windows x64 if needed.
   https://dotnet.microsoft.com/en-us/download/dotnet/8.0
2. Start OneNotePenWheel.exe from app/. The Windows package includes that build.
3. Bring desktop OneNote to the foreground and open its Draw tab.
4. Press Ctrl+Alt+F10 or double-tap with the pen's barrel button held.
   The gesture centers the grip on the digitizer position at second contact when available, with a cursor fallback.
   For the keyboard shortcut, drag the grip to save a preferred position.

Wheel actions
Use Undo or Redo above the wheel. Stroke eraser removes entire strokes.
Point eraser selects a precision eraser. If the mode cannot be selected
automatically, choose it in the OneNote eraser menu when it opens.

Placement test
Double-tap a visible point near the bottom of the OneNote page. Note where
the grip appears, then use Copy last pen placement from the wheel tray icon
and paste the report. Windows cursor samples are recorded in memory for
the latest pen launch. They are not independent measurements of the tip.

Start menu and auto-launch
Keep this project folder in place and run the following command from it:

    powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Setup-OneNotePenWheel.ps1

Search Windows Start for OneNote Pen Wheel to open it manually. The setup
also starts a background watcher at sign-in. The watcher starts the wheel
when desktop OneNote opens, including if it is already open at setup time.
Run the same command with -Uninstall to remove both shortcuts.

Build from this folder with the .NET 8 SDK or a compatible newer SDK

    dotnet build

If MSBuild reports MSB3027 or MSB3021 because OneNotePenWheel.exe is in use,
right-click the Pen Wheel tray icon, select Quit, and rebuild. You can
also build into a separate folder while the existing copy runs:

    dotnet build --artifacts-path artifacts

Publish Windows x64

    dotnet publish source/OneNotePenWheel.csproj -c Release -r win-x64 --self-contained false -p:DebugType=None -o app

Run the executable from app/.
Keep the executable, DLL, and JSON files together.

Changes from upstream
The keyboard shortcut is Ctrl+Alt+F10. The wheel can open at a pen double-tap
without AutoHotkey when the device reports the barrel button through Windows
Raw Input. The wheel opens only with desktop OneNote in the foreground.
It captures visible pen tiles in memory and selects the original ribbon
control via UI Automation. English and common German pen names are supported
when OneNote exposes matching labels. The UI debug export, Desktop log, and
synthetic mouse-click fallback were removed.

Remove
Quit from the tray and delete the extracted folder. To remove the saved
position, delete %APPDATA%\OneNotePenWheel. If you ran setup, use -Uninstall
to remove the Start menu and automatic launch shortcuts.
