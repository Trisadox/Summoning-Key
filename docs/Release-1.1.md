## [Download Summoning Key 1.1.0 for Windows](https://github.com/Trisadox/Summoning-Key/releases/download/v1.1.0/Summoning-Key-Windows.zip)

**Choose `Summoning-Key-Windows.zip`, not “Source code”.** This portable release includes the map installation helper, configurable OBS recording, quick start and player guide. You need 64-bit Windows 10 or 11, Steam, your own installed [World at War](https://store.steampowered.com/app/10090/) and [.NET Framework 4.8 or newer](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48).

### Install or update

1. Start the regular game once through Steam, reach the menu and quit. Leave Steam signed in.
2. Right-click the ZIP → **Extract All**. Open **Summoning Key.exe** in the extracted folder. Keep `7zip` beside it.
3. Pick a map → **Play solo**, or open **Browse maps → Install** for a trusted custom release. Keep Summoning Key open until WaW closes.

**Already using Summoning Key?** If you have an earlier 1.1 build without **Recording** beside **Record solo**, download this updated ZIP. Close WaW first, then the launcher. Extract the entire ZIP into a fresh folder and update your shortcut. Your maps, profiles and recording preference stay in place. If prompted for the game folder, select the one containing `CoDWaW.exe`.

### What's new

- **Browse and install maps** from Call of Duty Repo, UGX Mods and ZombieModding. Compare releases, search over 1,800 grouped titles offline, sort by date or popularity, hide installed maps and open matching Zombies World Records boards. Listings refresh automatically.
- **Install or keep a download.** Supported packages are extracted without running downloaded EXEs. The launcher verifies the map, records its source and removes temporary downloads. Some mirrors require a browser step.
- **Solo play improvements:** Steam display names on the in-game scoreboard, improved 65–120° FOV and weapon framing, recovery from the online-profile prompt on compatible maps, and longer Perk-a-Cola draw distances. Supported solo maps temporarily use adjusted mod files, which the launcher restores on exit.
- **Optional Discord Rich Presence** shows the selected map, mode, elapsed time and public artwork. Choose **Discord → Enable** to share your activity.
- **Configurable OBS recording** starts with gameplay, pauses with the solo simulation and starts a new file after a detected restart by default. Cancelling a restart keeps the current file. Quitting ends capture.
- **Play together:** compare map versions and host or join a 2–4 player home or virtual LAN game.

**Optional map features:** [T4M Enhanced R49](https://github.com/JBShady/T4M-Enhanced/releases/tag/r49) is needed for some maps, custom-map FOV and the extra **Quit to desktop** option on supported maps. You can play the original maps without T4M.

### Choose your recording setup

Recording is optional and off by default for new users. It requires Windows 11, Steam WaW 1.7 and 64-bit [OBS Studio 32](https://obsproject.com/). Open **Recording** beside **Record solo** to tune your settings without changing OBS scenes or profiles.

| Tab | What you can change |
| --- | --- |
| **Video** | Resolution, FPS, graphics adapter, encoder, preset, quality or bitrate, keyframes and B-frames |
| **Audio and files** | Game audio, volume, AAC or Opus, sample rate, channels, MKV or fragmented MP4, filename order and destination |
| **Capture** | Scaling, aspect ratio, color, cursor, capture rate, pause buffer and whether to split recordings on restart |
| **Advanced** | Audio sync, H.264 profile, AMD pre-analysis, NVIDIA multipass and tuning, Intel latency and x264 tuning |

**Automatic** prefers hardware AV1, then hardware H.264, then CPU x264. You can also select AMD AMF, NVIDIA NVENC, Intel Quick Sync or x264 directly. Available encoders depend on your hardware and drivers.

Try **Test clip** to write a two-second color card without launching WaW. Click **Save**, then check **Record solo** before **Play solo**. The default is 1440p60, Quality 18, MKV and stereo AAC. Try 1080p30 to reduce load. Find your files under **Map folders → OBS recordings**. Only the game and optional game audio are captured, not the desktop or microphone.

[Recording guide and screenshot](https://github.com/Trisadox/Summoning-Key/tree/v1.1.0#record-solo-with-obs-studio) · [Troubleshooting](https://github.com/Trisadox/Summoning-Key/tree/v1.1.0#troubleshooting) · [Player guide](https://github.com/Trisadox/Summoning-Key/blob/v1.1.0/docs/Guide.txt) · [Report a problem](https://github.com/Trisadox/Summoning-Key/issues/new)

The executable is unsigned. To verify the ZIP, run `Get-FileHash .\Summoning-Key-Windows.zip -Algorithm SHA256` in PowerShell and compare it with the [SHA-256 checksum](https://github.com/Trisadox/Summoning-Key/releases/download/v1.1.0/Summoning-Key-Windows.zip.sha256). The `7zip` folder contains the unmodified 7-Zip 26.06 tools, license and corresponding source. No game, maps, OBS, T4M or personal settings are bundled.

Trisadox · `364045616+Trisadox@users.noreply.github.com`

**THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.** Free for noncommercial use with the retail game.
