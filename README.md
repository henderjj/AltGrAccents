# Alt Gr Accents

Hold Alt Gr and a key to choose from its accented letters or related symbols, like a long press on a phone keyboard. Runs in the system tray on Windows 11.

![The popup for E, showing accented letters, the euro sign and Greek letters, with ê highlighted](docs/accents.png)

## Getting started

### Download the release

If you don't want to build from source, use the ready-built program:

1. Install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (x64) if you don't already have it.
2. Download `AltGrAccents.exe` from the [latest release](https://github.com/henderjj/AltGrAccents/releases/latest) and put it in a folder of its own. It creates its settings file next to itself.
3. Run it. Its é icon appears in the system tray, possibly behind the ^ arrow.

The program isn't code-signed, so Windows may show a SmartScreen warning the first time you run it.

### Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). In the project folder, run:

```powershell
dotnet publish src -c Release -o app
```

Then start `app\AltGrAccents.exe`.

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

Right-click the tray icon to turn it off temporarily, start it with Windows, or edit the characters and timings. The settings are in `AltGrAccents.txt` next to the program, and changes apply when you save. Delete the file and restart to get the defaults back.

If you move the program, run it once from its new location so that "Start with Windows" follows it.

## Privacy

To spot Alt Gr, the program has to see every key press, using a Windows keyboard hook. It keeps only which keys are currently held, in memory. It does not record what you type and makes no network connections.

## Limitations

- The normal Alt Gr character appears when you release the key, not when you press it.
- It has no effect in programs running as administrator, unless it is run as administrator too.

## Tests

`dotnet run --project tests` checks the key-handling logic. `Tests.exe --live <path to AltGrAccents.exe> <screenshot folder>` drives the real program in a small test window for about 20 seconds; close any running copy first and leave the keyboard and mouse alone.

## Licence

[MIT](LICENSE)
