# Alt Gr Accents: guide for coding agents

A Windows 11 tray app (C#, .NET 10, WinForms, no NuGet packages). Holding Alt Gr and a key opens a popup of accented letters, Greek letters or symbols; letting go of Alt Gr types the highlighted one. A quick tap still gives the keyboard's normal Alt Gr character. See `README.md` for how it behaves for users.

## Commands

Run these in PowerShell from the repository root. `global.json` pins the .NET 10 SDK.

```powershell
dotnet build src -c Release              # compile the app
dotnet run --project tests -c Release    # logic tests: fast, safe, run after every change
dotnet publish src -c Release -o app     # runnable copy in app\
.\installer\build.ps1                    # app and installer in dist\ (needs Inno Setup 6.6 or later)
```

Two more tests affect the PC they run on. **Ask the user before running either of them.**

- **Live test:** `.\tests\bin\Release\net10.0-windows\Tests.exe --live <path to AltGrAccents.exe> <existing folder for screenshots>`. Sends real key presses and mouse clicks to its own window for about 20 seconds, so nobody can use the PC meanwhile. Needs a UK keyboard layout and no running copy of the app. Temporarily replaces the user's settings file, then restores it.
- **Installer test:** `.\installer\test.ps1`. Really installs and uninstalls the app. Stops if the app is already in use on the PC. GitHub Actions runs it on every push, so it rarely needs running locally.

## Layout

| File | Role |
|---|---|
| `src/KeyEngine.cs` | Decides what each key press means. A state machine (Idle, Waiting, Open) with no Windows calls; it reaches Windows through `IEngineHost`. |
| `src/CharacterMap.cs` | Parses the settings file and looks up a key's characters for the current keyboard layout. |
| `src/KeyboardHook.cs` | Installs the keyboard hook and runs the engine on its own thread. |
| `src/PopupForm.cs` | Draws the popup. |
| `src/TrayApp.cs` | Tray icon and menu, settings file, "Start with Windows". |
| `src/Native.cs` | Windows API declarations and `SendInput`. |
| `src/AltGrAccents.txt` | Default characters and timings, embedded in the exe. |
| `tests/EngineTests.cs` | Logic tests, using a simulated keyboard. |
| `tests/LiveTest.cs` | Live test against the real app. |
| `installer/` | Inno Setup script, build script and installer test. |

`tests/Tests.csproj` compiles `KeyEngine.cs`, `CharacterMap.cs` and `Native.cs` directly instead of referencing the app. If one of those starts to need another source file, add it there too.

## Rules that keep it safe

This program sits between the user and their keyboard, so a mistake can stop them typing.

- **Never hold back a modifier key's release.** `KeyEngine.OnKey` always lets Ctrl, Alt, Shift and Windows key releases through, so they can't get stuck down.
- **Keep the hook thread fast.** Windows drops slow keyboard hooks. No file access, UI work or waiting there; send popup changes to the UI thread and calls into the engine to the hook thread.
- **The popup must never get stuck on screen.** It may only be visible while Alt Gr is down. Two independent checks enforce that: the engine's watchdog and the guard timer in `PopupForm`. Keep both.
- **The popup must never take focus** from the app being typed in.
- **Ignore our own key presses.** Everything the app sends carries `OurTag`; the hook skips it. Untagged sends would be handled as if the user had typed them.
- **Privacy is a promise in the README.** Don't record or log what is typed, and don't add network access.

## Things that are easy to get wrong

- On layouts with a true Alt Gr (such as UK), Windows sends an invented left Ctrl press with it, marked with scan code `0x21D`. On others (such as US), right Alt arrives alone. Both must work.
- Alt Gr can be released where the hook can't see it (lock screen, UAC prompt, administrator window). Check the real key state before trusting `_altGr`.
- Don't set `ShowInTaskbar = false` on the popup. It gives the window a hidden owner, and the installer's broadcast asking the app to close then never arrives.
- Changing `src/AltGrAccents.txt` only affects new users. Existing users keep their own file in `%APPDATA%\AltGrAccents`.
- Capitals are derived from the small letters. Greek capitals that look Latin (such as Α and Β) are deliberately left out by giving that key its own capital line, and a test checks this.
- Several names are shared between the app and `installer/AltGrAccents.iss`: the mutex `Local\AltGrAccents`, the message `AltGrAccents.Quit`, the `AltGrAccents` start-up entry and the settings folder. Change them in both places, bearing in mind that installed versions still use the old ones.
- Never change `AppId` in the installer script. Updates would install alongside the old version.

## Conventions

- Add or update a logic test for any change to `KeyEngine` or `CharacterMap`. For changes to the hook, popup or key sending, suggest the live test as well.
- Prefer the .NET libraries and small Windows API declarations over new packages.
- Comments explain why, not what. Keep them short.
- Text that users see is plain British English and says what to do next.
- In Markdown, don't wrap prose at a fixed width: one line per paragraph or list item.
- Update `README.md` when behaviour, settings or limitations change. If the popup's look changes, the screenshots in `docs/` need retaking.

## Releasing

Only release when the user asks. A pushed tag publishes to the public straight away.

1. Set `Version` in `src/AltGrAccents.csproj` and push it to `main`.
2. Push a tag that matches, such as `v1.2.0`.

`.github/workflows/build.yml` then builds, tests and publishes the release. Don't upload locally built files. If you must, use `installer/build.ps1`, which leaves out debug information that would reveal local folder names.
