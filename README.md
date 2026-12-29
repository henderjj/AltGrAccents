# Alt Gr Accents

Hold Alt Gr and a key to choose from its accented letters or related symbols, like a long press on a phone keyboard. Runs in the system tray on Windows 11.

![The popup for E, showing accented letters, the euro sign and Greek letters, with ê highlighted](docs/accents.png)

## Getting started

### Download the release

If you don't want to build from source, use the ready-built installer:

1. Download `AltGrAccents-Setup.exe` from the [latest release](https://github.com/henderjj/AltGrAccents/releases/latest) and run it. It installs for your account only, so it doesn't need administrator rights.
2. If it says the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64) is missing, install that too.
3. Start Alt Gr Accents. Its é icon appears in the system tray, possibly behind the ^ arrow.

To update, run the newer installer. To remove it, use Settings > Apps > Installed apps.

If you'd rather not install anything, download `AltGrAccents.exe` instead and run it from any folder.

Neither file is code-signed, so Windows may show a SmartScreen warning the first time you run it.
### Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). In the project folder, run:

```powershell
dotnet publish src -c Release -o app
```

Then start `app\AltGrAccents.exe`.

To build the installer as well, install [Inno Setup](https://jrsoftware.org/isinfo.php) 6.6 or later and run `installer\build.ps1`. It puts `AltGrAccents-Setup.exe` in the `dist` folder.

## Using it

- **Tap** Alt Gr + key: you get the keyboard's normal Alt Gr character, as before.
- **Hold** Alt Gr + key for 0.4 seconds: the popup appears above the tray. Let go of Alt Gr to insert the highlighted character.
- **Choose a different one**: press its number, use the arrow keys, tap the same key again, press Space, or click it.
- **Capitals**: hold Shift as well, or press Shift while the popup is open. Caps Lock works too.
- **Greek letters**: these come after the accents on the matching key, such as d for δ, l for λ and s for σ, with θ on q and t, ω on o and w, and χ on c and x. Add Shift for Γ Δ Θ Λ Ξ Π Σ Φ Ψ Ω. Where there is a second row, the down arrow reaches it.
- **Close it without typing**: press Esc or any other key, click anywhere else, right-click the popup, or click its ✕.

| Hold Alt Gr + P | Hold Alt Gr + = |
|---|---|
| ![The popup for P, with the Greek letter pi highlighted](docs/greek.png) | ![The popup for the equals key, with the approximately-equal sign highlighted](docs/symbols.png) |

The popup can only exist while Alt Gr is held down. It also closes if you switch window or do nothing for 10 seconds, and a separate check hides it if Alt Gr turns out not to be pressed.

## Settings

Right-click the tray icon to turn it off temporarily, start it with Windows, or edit the characters and timings. The settings are in `%APPDATA%\AltGrAccents\AltGrAccents.txt`, and changes apply when you save. Delete the file and restart to get the defaults back.

Version 1.0 kept this file next to the program. It is moved to the new place if you replace the old `AltGrAccents.exe` with the new one and run it. The installer also copies it across if your old copy was set to start with Windows; you can then delete the old folder.

If you use the program without installing it and move it, run it once from its new location so that "Start with Windows" follows it.

## Privacy

To spot Alt Gr, the program has to see every key press, using a Windows keyboard hook. It keeps only which keys are currently held, in memory. It does not record what you type and makes no network connections.

## Limitations

- The normal Alt Gr character appears when you release the key, not when you press it.
- It has no effect in programs running as administrator, unless it is run as administrator too.

## Tests

`dotnet run --project tests` checks the key-handling logic. `Tests.exe --live <path to AltGrAccents.exe> <screenshot folder>` drives the real program in a small test window for about 20 seconds; close any running copy first and leave the keyboard and mouse alone.

`installer\test.ps1` installs, updates and uninstalls the built installer. It is meant for a clean PC and stops if Alt Gr Accents is already in use.

GitHub builds the program and runs the logic and installer tests on every push and pull request. The live test isn't included, because it needs a UK keyboard layout.

## Releasing

1. Change `Version` in `src\AltGrAccents.csproj` and push it to `main`.
2. Push a matching tag, for example `git tag v1.2.0` and then `git push origin v1.2.0`.

GitHub then builds and tests that version and, if everything passes, publishes the release with both files attached.
## Licence

[MIT](LICENSE)
