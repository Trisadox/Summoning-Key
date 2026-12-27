## [Download Summoning Key 1.2.0 for Windows](https://github.com/Trisadox/Summoning-Key/releases/download/v1.2.0/Summoning-Key-Windows.zip)

**Recording is now configurable.** Open **Recording** beside **Record solo** to tune OBS for your PC. You no longer need an AMD AV1 GPU to record.

### Install or update

1. Use 64-bit Windows 10 or 11 with [.NET Framework 4.8 or newer](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) and your own installed [Steam copy of World at War](https://store.steampowered.com/app/10090/). Start the regular game once, reach the menu, then quit. Leave Steam signed in.
2. Close the old launcher after WaW exits. Download **Summoning-Key-Windows.zip**, not **Source code**. Right-click → **Extract All** into a fresh folder. Keep `7zip` beside **Summoning Key.exe**.
3. Open **Summoning Key.exe** and choose **Play solo** or **Browse maps**. Existing maps, profiles and the **Record solo** preference stay in place. Keep the launcher open until WaW closes.

### Choose your recording setup

| Tab | What you can change |
| --- | --- |
| **Video** | Resolution, FPS, graphics adapter, encoder, preset, quality or bitrate, keyframes and B-frames |
| **Audio and files** | Game audio, volume, AAC or Opus, sample rate, channels, MKV or fragmented MP4, filename order and destination |
| **Capture** | Scaling, aspect ratio, color, cursor, capture rate, pause buffer and whether to split recordings on restart |
| **Advanced** | Audio sync, H.264 profile, AMD pre-analysis, NVIDIA multipass and tuning, Intel latency and x264 tuning |

**Automatic** prefers hardware AV1, then hardware H.264, then CPU x264. You can also select AMD AMF, NVIDIA NVENC, Intel Quick Sync or x264 directly. Available encoders depend on your hardware and drivers.

Try **Test clip** to write a two-second color card without launching WaW. Click **Save**, then check **Record solo** before **Play solo**. The default is 1440p60, Quality 18, MKV and stereo AAC. Try 1080p30 to reduce load. Find your files under **Map folders → OBS recordings**.

Recording is optional and off by default for new users. It requires Windows 11, Steam WaW 1.7 and 64-bit [OBS Studio 32](https://obsproject.com/). It captures only the game and optional game audio, not the desktop or microphone. Your OBS scenes and profiles are not changed.

[Recording guide and screenshot](https://github.com/Trisadox/Summoning-Key/tree/v1.2.0#record-solo-with-obs-studio) · [Troubleshooting](https://github.com/Trisadox/Summoning-Key/tree/v1.2.0#troubleshooting) · [Report a problem](https://github.com/Trisadox/Summoning-Key/issues/new)

The Windows ZIP is unsigned. Compare `Get-FileHash .\Summoning-Key-Windows.zip -Algorithm SHA256` with the [SHA-256 checksum](https://github.com/Trisadox/Summoning-Key/releases/download/v1.2.0/Summoning-Key-Windows.zip.sha256). It includes the unmodified 7-Zip 26.06 tools, license and matching source. No game, maps, OBS, T4M or personal recording settings are bundled.

Trisadox · `364045616+Trisadox@users.noreply.github.com`

**THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.** Free for noncommercial use with the retail game.
