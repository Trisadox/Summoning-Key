## [Download Summoning Key 1.1.0 for Windows](https://github.com/Trisadox/Summoning-Key/releases/download/v1.1.0/Summoning-Key-Windows.zip)

**Choose `Summoning-Key-Windows.zip`, not “Source code”.** This is the ready-to-run version for 64-bit Windows 10/11. It includes the map installation helper, quick start and player guide. You need Steam, your own installed [World at War](https://store.steampowered.com/app/10090/) and [.NET Framework 4.8 or newer](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48).

1. Start the regular game once through Steam, reach the menu and quit. Leave Steam signed in.
2. Right-click the ZIP → **Extract All**. Open **Summoning Key.exe** in the extracted folder. Keep `7zip` beside it.
3. Pick a map → **Play solo**, or open **Browse maps → Install** for a trusted custom release. Keep Summoning Key open until WaW closes.

**Updating from 1.0?** Close WaW first, then the launcher. Extract the entire new ZIP into a fresh folder and update your shortcut. No need to reinstall your maps. If prompted for the game folder, select the one containing `CoDWaW.exe`.

### What's new

- **Browse and install maps** from Call of Duty Repo, UGX Mods and ZombieModding. Compare releases, search over 1,800 grouped titles offline, sort by date or popularity, hide installed maps and open matching Zombies World Records boards. Listings refresh automatically.
- **Install or keep a download.** Supported packages are extracted without running downloaded EXEs. The launcher verifies the map, records its source and removes temporary downloads. Some mirrors require a browser step.
- **Solo play improvements:** Steam display names on the in-game scoreboard, improved 65–120° FOV and weapon framing, recovery from the online-profile prompt on compatible maps, and longer Perk-a-Cola draw distances. Supported solo maps temporarily use adjusted mod files, which the launcher restores on exit.
- **Optional Discord Rich Presence** shows the selected map, mode, elapsed time and public artwork. **Optional OBS recording** saves 1440p60 AV1 with game audio, pauses with gameplay and separates detected restarts into different MKVs. Both are off by default.
- **Play together:** compare map versions and host or join a 2–4 player home or virtual LAN game.

**Optional extras:** [T4M Enhanced R49](https://github.com/JBShady/T4M-Enhanced/releases/tag/r49) is needed for some maps, custom-map FOV and the extra **Quit to desktop** option on supported maps. Recording requires Windows 11, Steam WaW 1.7, 64-bit OBS Studio 32 and AMD hardware AV1 encoding. No game files, custom maps, T4M or OBS installation are included.

[Setup and troubleshooting](https://github.com/Trisadox/Summoning-Key/tree/v1.1.0#troubleshooting) · [Player guide](https://github.com/Trisadox/Summoning-Key/blob/v1.1.0/docs/Guide.txt) · [Report a problem](https://github.com/Trisadox/Summoning-Key/issues/new)

The executable is unsigned. To verify the ZIP, run `Get-FileHash .\Summoning-Key-Windows.zip -Algorithm SHA256` in PowerShell and compare it with the [SHA-256 checksum](https://github.com/Trisadox/Summoning-Key/releases/download/v1.1.0/Summoning-Key-Windows.zip.sha256). The `7zip` folder contains the unmodified 7-Zip 26.06 tools, license and corresponding source.

Trisadox · `364045616+Trisadox@users.noreply.github.com`

**THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.** Free for noncommercial use with the retail game.
