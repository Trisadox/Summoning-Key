<p align="center"><img src="src/SummoningKey.png" width="88" alt=""></p>
<h1 align="center">Summoning Key</h1>
<p align="center"><strong>Browse, install and play Call of Duty: World at War Zombies maps on Steam.</strong><br>
Launch a solo run, host a LAN game or record an attempt from one Windows app.</p>

<p align="center">
  <a href="https://github.com/Trisadox/Summoning-Key/releases/latest/download/Summoning-Key-Windows.zip"><img src="docs/download.svg" width="320" alt="Download Summoning Key for Windows (ZIP)"></a><br>
  <sub>Windows 10/11 x64 · Portable ZIP · No installer or administrator rights needed</sub>
</p>
<p align="center">
  <a href="https://github.com/Trisadox/Summoning-Key/releases/latest">Release notes</a> ·
  <a href="docs/Guide.txt">Player guide</a> ·
  <a href="#troubleshooting">Troubleshooting</a> ·
  <a href="https://github.com/Trisadox/Summoning-Key/issues/new">Report a problem</a>
</p>

## First time? Start here

You need your own installed [Steam copy of World at War](https://store.steampowered.com/app/10090/) and [.NET Framework 4.8 or later](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48). **No Plutonium, Git, Python or separate map manager is required.** The game and custom maps are not included.

1. **Run World at War once.** In Steam, launch the regular Singleplayer / Co-op game, not Multiplayer. Reach the main menu, quit the game and leave Steam signed in.
2. **[Download the Windows ZIP](https://github.com/Trisadox/Summoning-Key/releases/latest/download/Summoning-Key-Windows.zip)** and right-click it → **Extract All**. Keep the entire folder together, including `7zip`. Don't run the EXE from inside the ZIP.
3. **Open `Summoning Key.exe`.** The launcher finds your Steam library, the four original maps and any installed mods. If you see **Setup required**, use [Game folder](#troubleshooting).
4. **Pick a map → Play solo.** Try Nacht der Untoten first. Keep Summoning Key open until the game closes so it can restore temporary settings and map files.

**Upgrading?** Close WaW, wait for the launcher to finish cleanup, then close it. Extract the **whole new ZIP** to a fresh folder and update any shortcuts. Don't copy just the EXE. Your maps, profiles and **Record solo** preference stay in place.

**New in [1.1](docs/Release-1.1.md):** [Browse and install maps](#install-your-first-custom-map), share your current map on Discord and [configure OBS recording](#record-solo-with-obs-studio) for your hardware. If you already have an earlier 1.1 build, look for **Recording** beside **Record solo**. If the button is missing, download the current ZIP.

![Summoning Key showing Bowser's Castle, Cheese Cube Unlimited and the four original Zombies maps, with the Bowser's Castle gallery open](docs/library.png)

*The installed library shows [Bowser’s Castle](https://www.ugx-mods.com/forum/map-releases/29/bowsers-castle/18561/) by Drew629. Use the arrows to browse its six screenshots.*

## Install your first custom map

1. With WaW closed, choose **Browse maps** (`Ctrl+B`). Search by title or creator. **Hide installed maps** filters out maps you already have.
2. Choose a title, then a **release** under its preview. Check **Release page** for the author's requirements, especially [T4M](#optional-t4m-setup). Different sites may offer different versions.
3. Choose **Install** for a release you trust. Select the map package if prompted. Summoning Key downloads it, extracts the map files, checks that the level appears in the library and removes the temporary download.
4. Choose **Show installed → Play solo**. No need to move files or run the installer yourself.

![Browse maps showing seven results for winter, with the snowy courtyard in Winter Dust 2 and releases from Call of Duty Repo and UGX Mods](docs/browse.png)

*Searching for `winter` brings up [Winter Dust 2](https://callofdutyrepo.com/2026/12/13/winter-dust-2-t4m/) by [BlackRaven](https://www.ugx-mods.com/forum/map-releases/29/winter-dust-2-t4m/24929/), with its preview from Call of Duty Repo.*

| Choose | What happens |
| --- | --- |
| **Install** | Adds a supported map to your local `mods` folder. It won't run downloaded EXEs or overwrite installed maps. The Windows release includes the 7-Zip helper. |
| **Download** | Saves a package to a new file you choose, without installing it. |
| **Release page** | Opens the author's instructions, dependencies and other mirrors. |
| **View leaderboard** | Opens a Zombies World Records board. Records aren't map downloads. |

The catalog combines [Call of Duty Repo](https://callofdutyrepo.com/category/wawmaps/), [UGX Mods](https://www.ugx-mods.com/forum/map-releases/29/) and [ZombieModding](https://zombiemodding.com/index.php?action=downloads&sa=categories&cat=17) with [Zombies World Records](https://zwr.gg/leaderboards/waw). Mixed WaW/BO1 boards are matched to known WaW releases. **Over 1,800 grouped titles** are searchable offline in this release. Not every listing has a working download.

**Newest releases** uses dates from across the catalog or the selected site. There are 12 sorting options, including COD Repo dates and last known views, creator, installation status, source count and record categories. Browse maps checks all four sources in the background, skipping sites refreshed in the last 30 minutes. **Update listings** (`F5`) checks the selected source immediately. Saved listings remain available if a site is down.

<details>
<summary><strong>A browser opened, or I already downloaded a map</strong></summary>

Finish the download and leave the Install window open. For a new MediaFire file in your Windows Downloads folder, Summoning Key checks the expected filename and download origin. After a successful automatic install, it removes the matching EXE. If the file was renamed, saved elsewhere or can't be verified, select **Use downloaded file...**. Manually selected files are kept.

Automatic install supports common NSIS map installers and single-mod ZIP, RAR and 7Z packages. The in-app download limit is 8 GB on local NTFS storage; the extraction limit is 12 GB. A successful format check is not a safety guarantee. Only use releases you trust.

For a manual install, follow the creator's instructions. Put the **extracted map folder** directly inside `%LOCALAPPDATA%\Activision\CoDWaW\mods` or the Steam game's `mods` folder. For example, use `mods\Example Map\mod.ff`, not `mods\Example Map\Example Map\mod.ff`. Keep one copy. The launcher watches both folders and updates installed badges automatically.

</details>

## In the launcher

| Feature | How to use it |
| --- | --- |
| **Library and artwork** | Search by title or map ID (`Ctrl+F`), or filter **All / Community / Originals**. Click the banner to enlarge local art or cached UGX images. Use `←` / `→` and `Esc`. **Map details** lets you change the matched release, look up a UGX link or choose local details only. |
| **Solo launch** | Press `Enter`, double-click a map or choose **Play solo**. Compatible T4M maps can recover from the online-profile prompt. For maps with a special start screen, try **Open menu**. **Copy command** copies the console command. |
| **Steam display name** | At launch, the app reads the signed-in player's locally cached Steam display name for the in-game scoreboard. It never uses the Steam login name. If unavailable, WaW keeps its existing name. |
| **Solo FOV** | Choose **65–120°** (default **110°**) before launching. Weapon framing adjusts as you aim. T4M uses `cg_fov_user` for supported cameras. For an unusual spawn camera, set **Map details → Map's normal FOV**. This changes framing, not animations. |
| **Perk machine visibility** | Solo launches extend the draw distance of recognized machines on supported custom maps. Normal detail transitions, walls, fog and map scripts still apply. [How temporary files work](#what-changes-on-my-pc) |
| **Quit to desktop** | With T4M R49, choose **Esc → Quit → Quit to desktop** on the originals and compatible custom maps. A custom menu or a mod's own `mod_ex.ff` can prevent the extra button. Menu and co-op launches don't auto-exit. |

### Play with a friend

For **2–4 players**, each person needs their own Steam copy, matching game and map versions, and access to the same LAN. WaW online profile registration isn't required for this workflow.

1. Everyone selects the same map → **Co-op**. Use **Copy code** and paste a friend's code to compare builds. It's a fingerprint, not a lobby invite.
2. Choose **Home LAN** and your own adapter. In different homes, first set up a shared private virtual network, then select **Virtual LAN**. See **Setup guide** in the app or the [player guide](docs/Guide.txt).
3. Host: **Host LAN → Game Setup → Nazi Zombies** and select the map. Guests: pick distinct slots **Player 2–4**, choose **Find LAN**, then select **LAN** as the source in WaW and refresh.
4. Start from the host's lobby. If the lobby doesn't appear, check adapters, versions and firewall permissions. Leave the firewall enabled. Compatibility varies by map and game build.

### Record solo with OBS Studio

**Off by default.** Requires Windows 11, Steam WaW 1.7 and a 64-bit [OBS Studio](https://obsproject.com/) 32 installation. Recording is optional. OBS doesn't need to be open, and your OBS scenes and profiles stay unchanged.

1. Open **Recording** beside **Record solo**. **Video** controls resolution, FPS, encoder, preset, quality or bitrate, keyframes and B-frames. Automatic prefers hardware AV1, then hardware H.264, then CPU x264. You can explicitly choose AMD AMF, NVIDIA NVENC, Intel Quick Sync or CPU x264.
2. **Audio and files** controls the destination, filename order, MKV or fragmented MP4, game audio and audio quality. **Capture** controls scaling, color, cursor, pause and restart behavior. **Advanced** adds audio sync and encoder-specific tuning.
3. **Test clip** writes a two-second color card using your choices without capturing the desktop or a game. Choose **Save**, check **Record solo**, then choose **Play solo**. Open **Map folders → OBS recordings** to find your videos.

![Recording settings with resolution, FPS, hardware or software encoder, quality and bitrate controls](docs/recording.png)

The default is **1440p60**, Quality 18, MKV and 48 kHz stereo AAC in `Videos\Summoning Key`. For lower load, try **1080p30**. For broader playback support, choose **H.264 + MP4**. Encoder availability depends on your hardware and drivers. **Test clip** checks the encoder and file output, not game performance under load. **Reset defaults → Save** restores the starting settings.

By default, recording begins with gameplay, pauses with the simulation and splits at a detected level restart. Cancelling the restart keeps the current file. For one file per session, turn off **Capture → New file on level restart**. Quitting stops recording. The recorder reads match state from the launched solo game. Menus that don't pause the simulation can still appear. Only WaW and its optional game audio are captured, not the desktop or microphone.

### Discord Rich Presence

**Off by default.** Open Discord desktop, allow activity sharing, then choose **Discord → Enable** in the launcher. No bot, token or custom application ID is needed. Preview the selected map, public artwork and status in the app. Starting a game pins the launch map, mode and elapsed time until exit. A release link appears when available. Choose **Discord → Turn off** to stop sharing.

### Optional T4M setup

**The original maps work without T4M.** Some community maps require it. [T4M Enhanced R49](https://github.com/JBShady/T4M-Enhanced/releases/tag/r49) also enables community-map FOV adjustments, the extra quit button and compatible solo-start recovery. It is third-party software, affects the whole game installation and is **not** installed by Summoning Key.

<details>
<summary><strong>Install or remove T4M Enhanced R49</strong></summary>

1. Read the [author's notes](https://github.com/JBShady/T4M-Enhanced/blob/r49/README.md). R49 includes DXVK and can change the game's large-address setting. Check compatibility with ReShade or other graphics mods.
2. Close WaW. In Steam choose **Manage → Browse local files**. Back up `CoDWaW.exe` and any existing `d3d9.dll`, `d3d9.ini`, `dxvk.dll` and `dxvk.conf` outside the game folder.
3. Download **d3d9.7z** from the [official R49 release](https://github.com/JBShady/T4M-Enhanced/releases/tag/r49). Extract it with [7-Zip](https://www.7-zip.org/) or another compatible utility. Place the files **beside `CoDWaW.exe`**, not in `mods` or a nested folder.
4. To undo the change, close WaW, remove only the added files and restore your backups. For DXVK, GPU selection and frame limiting, see **Optional performance tuning** in the [player guide](docs/Guide.txt).

</details>

## Troubleshooting

| Problem | What to do |
| --- | --- |
| **Setup required** or no maps | In Steam, right-click World at War → **Manage → Browse local files**. Use **Game folder** in the launcher to select the folder containing `CoDWaW.exe`, `main` and `zone`, not `mods`. Press `F5`. |
| Missing custom map | Open **Map folders → Show scan warnings** if available. Check for an extra wrapper folder, incomplete download or duplicate installation. |
| Missing 7-Zip helper | Re-extract the entire Windows ZIP. Keep `7zip` next to `Summoning Key.exe`. GitHub's **Source code** archives are not ready-to-play builds. |
| Recording fails or the encoder is unavailable | Open **Recording → Video**, select **Automatic** or **CPU / x264 H.264** with the **veryfast** preset, and try **Test clip**. Check that the destination is writable. Uncheck **Record solo** to play without OBS. |
| No direct download | Try a different source, **Open mirror** or **Release page**. For browser downloads, [follow the manual steps](#install-your-first-custom-map). |
| Online profile screen | Wait a few seconds for solo-start recovery on compatible maps. If needed, decline online profile creation, try **Open menu** and check the map's requirements. |
| Windows blocks the EXE | The build is unsigned. Verify the download source and checksum. Don't disable Windows protection. You can also [build from source](#build-from-source). |

Still stuck? [Report a problem](https://github.com/Trisadox/Summoning-Key/issues/new) with the launcher version, map and release link, Windows version, T4M version if used, and the exact error. Remove personal paths, account details and network addresses.

## What changes on my PC?

- Preferences and cached artwork live in `%LOCALAPPDATA%\SummoningKey`. Earlier launcher settings migrate on first start. The original maps use `mods\summoning_key_camera` above 65° or at every FOV with T4M. WaW keeps separate stats for this folder; old stats stay in place.
- For supported solo launches, the app temporarily adds its own `mod_ex.ff` without replacing another mod's extension. For perk visibility it can temporarily swap supported custom map files, keeping originals alongside as `.sk-perks-*.bak`. **Close WaW first and let the launcher restore the files.** After an interruption, reopen Summoning Key with WaW closed. Never delete the backups to resolve a conflict.
- Original, menu and LAN launches do not rewrite map data. T4M R49 can extend rigid-object draw distance when no targeted adjustment is available. The launcher restores temporary camera and draw-distance settings on exit. On original maps and compatible Backrooms builds, it uses a launch-specific log to detect a return to the menu.
- Search and map comparisons run locally. Updates, previews and downloads contact the relevant sites. Discord sharing uses public images and links, not local files. **Uninstall:** close the game and launcher, then delete the extracted app folder. See [Guide.txt](docs/Guide.txt) for optional cleanup. Leave your maps and profiles alone.

## Build from source

Players should use the **[Windows ZIP](https://github.com/Trisadox/Summoning-Key/releases/latest/download/Summoning-Key-Windows.zip)**. Developers can run `.\build.cmd test` from the repository root on Windows with .NET Framework 4.8. The launcher builds to `dist\Summoning Key.exe`. The [build guide](docs/Building.md) covers the optional 7-Zip helper, live checks, screenshots and release packaging.

## Credits

By [Trisadox](https://github.com/Trisadox) · `364045616+Trisadox@users.noreply.github.com`. Free, noncommercial **New Game Materials** for the retail game, subject to the game and Mod Tools terms. Maps and images belong to their respective creators. The Windows ZIP includes the unmodified [7-Zip](https://www.7-zip.org/) 26.06 command-line helper by Igor Pavlov, its license and matching source. No WaW executable, SDK, maps, T4M, OBS installation or personal profiles are bundled.

**THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.** Not affiliated with Steam, T4M, OBS, Discord or the listed map directories.
