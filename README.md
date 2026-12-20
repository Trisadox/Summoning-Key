<p align="center"><img src="src/SummoningKey.png" width="100" alt="Summoning Key"></p>

# Summoning Key

**[Download for Windows](https://github.com/Trisadox/Summoning-Key/releases/latest/download/Summoning-Key-Windows.zip)** · [All releases](https://github.com/Trisadox/Summoning-Key/releases) · [Player guide](docs/Guide.txt) · [Report a problem](https://github.com/Trisadox/Summoning-Key/issues/new)

A free Windows launcher for **Call of Duty: World at War Zombies on Steam**. Pick a map, set your solo field of view, and launch it. Summoning Key finds original and custom maps on your PC and helps friends start a LAN game.

**Trisadox** · `364045616+Trisadox@users.noreply.github.com` · [Contact via GitHub](https://github.com/Trisadox/Summoning-Key/issues)

**THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.** Unofficial, noncommercial project. Not affiliated with UGX, T4M or Steam.

![Summoning Key showing the map library, Solo FOV slider and Play solo button](docs/library.png)

*Example library using sample data and built-in artwork. No maps are included in the download.*

## First time? Start here

You need **Windows 10 or 11**, [.NET Framework 4.8](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) or later, Steam, and your own installed [World at War](https://store.steampowered.com/app/10090/). You do **not** need Plutonium, Python, Git or the UGX Map Manager to play.

1. Start **World at War** from Steam once. Choose the regular game, **not Multiplayer**. Reach the menu, close the game and leave Steam open.
2. [Download **Summoning-Key-Windows.zip**](https://github.com/Trisadox/Summoning-Key/releases/latest/download/Summoning-Key-Windows.zip). If you use the Releases page, choose this file under **Assets**, not **Source code**.
3. Right-click the ZIP → **Extract All**. Pick a folder you can keep, such as `Documents\Summoning Key`. Open the extracted folder and double-click **Summoning Key.exe**. No installer or administrator privileges are needed.
4. If the launcher says **Setup required**, right-click the game in Steam → **Manage → Browse local files**. In Summoning Key, click **Game folder** and select that same folder containing `CoDWaW.exe`. Don't choose your `mods` folder.
5. Select **Nacht der Untoten**, choose your **Solo FOV**, and click **Play solo**. If Steam asks, choose the regular game again. Keep the launcher open until WaW has exited.

The release is unsigned. Download only from this repository. If Windows or your security software blocks the file, don't disable protection. You can inspect and [build from source](#build-from-source) instead.

## Add a custom map

Get a map from a creator you trust, for example on the [UGX WaW releases board](https://www.ugx-mods.com/forum/map-releases/29/). Check the author's requirements first.

| What you downloaded | What to do |
| --- | --- |
| An `.exe` map installer | Run the trusted installer once, following the author's instructions. Do not put the installer in `mods`. |
| A `.zip`, `.rar` or `.7z` | Extract the **map folder**. Click **Map folders** in the launcher, or press **Windows + R**, paste `%LOCALAPPDATA%\Activision\CoDWaW\mods` and press Enter. Put the folder there. |

The files should look like this; filenames vary by map:

```text
mods
└── Example Map
    ├── mod.ff
    ├── example.ff
    └── example.iwd
```

Avoid `mods\Example Map\Example Map\mod.ff`. Keep just one installed copy. The launcher also checks the Steam game's `mods` folder. After installation, wait a few seconds or press **F5**. The launcher does not run installers or download maps for you.

**Play solo** starts the selected level. **Open menu** opens the mod's own menu instead, which some maps need. **Copy command** gives you the exact console command. **UGX details** lets you correct an ambiguous release or paste a first-page UGX link. Click the banner to enlarge it; use **← / →** and **Esc**.

## Which extras do I need?

| Feature | How to use it |
| --- | --- |
| Original maps | The four Steam maps are detected locally. At **65°** the base game is used. Higher settings use the bundled solo camera and map-specific weapon settings automatically. |
| Community maps | Follow the author's requirements. **[T4M Enhanced R49](https://github.com/JBShady/T4M-Enhanced/releases/tag/r49)** is needed for the launcher's community-map camera and extra quit button. Some maps, including Kino: Rezurrection 1.06, also require it to start. |
| Solo FOV and weapon framing | Choose **65–120°** before launch. The default is 110°. The launcher compensates for supported spawn cameras and adjusts weapon position while keeping sights aligned. It does not replace animations. For unusual cameras use **UGX details → Map's normal FOV**. |
| Return to the launcher | On supported custom maps, **Esc → Quit → Quit to desktop**. The original maps and compatible Backrooms build use a separate log-based exit detector. Custom menus or an existing `mod_ex.ff` can prevent the extra quit option. **Open menu** and **Co-op** do not auto-exit. |
| Artwork | Local loading screens, UGX release images and fallback illustrations are handled automatically. Some posts have no usable images. |
| Performance | No PC-specific settings are forced. See **Optional performance tuning** in [Guide.txt](docs/Guide.txt) for DXVK, GPU selection and using just one frame limiter. |

### Optional T4M setup

**T4M is third-party software and affects the whole WaW installation.** It is not included or installed by Summoning Key. R49 can patch the game executable's large-address setting and includes DXVK. Read its [installation notes](https://github.com/JBShady/T4M-Enhanced/blob/r49/README.md) first.

1. Close WaW. In Steam, choose **Manage → Browse local files**. Back up `CoDWaW.exe` and any existing `d3d9.dll`, `d3d9.ini`, `dxvk.dll` and `dxvk.conf` outside the game folder. If you use ReShade or another graphics mod, check compatibility before replacing anything.
2. From the [official R49 release](https://github.com/JBShady/T4M-Enhanced/releases/tag/r49), download **d3d9.7z**. Extract its contents with [7-Zip](https://www.7-zip.org/) or another compatible utility. Place the files **beside `CoDWaW.exe`**, not in `mods` or a nested `d3d9` folder.
3. Launch a supported custom map using **Play solo**. If a map has special startup instructions, follow them. To undo T4M, close WaW, remove only the files you added and restore your backups.

## Play with a friend

Both players need their own Steam installation of WaW, matching game/mod versions, and a shared local network. Online profile registration isn't required for the LAN flow. If prompted for a new online profile, stay offline in WaW.

1. Both players select the same map → **Co-op**. Use **Copy code** to compare builds. A code is a file fingerprint, not an invite.
2. Select **Home LAN** and your own active adapter. For households on separate networks, see the [virtual LAN instructions](docs/Guide.txt). A shared virtual network must already be set up.
3. Host: **Host LAN** → choose Zombies and the map. Guest: select **Player 2** → **Find LAN** → choose the host. Players 3 and 4 use their own slots.
4. Start the match from the host's lobby. If you cannot see it, check LAN source, versions, adapters, and firewall permissions. Do not disable your firewall. LAN compatibility varies by game build and map.

## Fixes, updates and privacy

- **Nothing shows up:** run WaW once, check **Game folder**, then press **F5**. Use **Map folders** to see scan warnings. The launcher deliberately omits support levels like the UGX customization room.
- **A map fails to start:** try **Open menu**, check the author's dependencies and remove duplicate mod folders. Avoid forcing developer or console logging options on community maps.
- **Updating:** close WaW first, wait for the launcher to finish cleanup, then close it. Extract the new release and replace the old launcher. If you use a desktop shortcut, point it at the new EXE.
- **Files changed:** the launcher stores preferences and cached images under `%LOCALAPPDATA%\DeadAir` for compatibility with earlier versions. It manages `mods\deadair_camera`, temporarily adds its own `mod_ex.ff` for supported solo launches, and restores the T4M camera preferences after exit. It won't overwrite another mod's extension. Original-map and Backrooms solo logging writes `console.log`; only the tagged game session is eligible for automatic closure.
- **Network:** the launcher fetches public UGX boards, matching posts and image thumbnails. Those requests reveal the requested URLs and your IP to the hosts. It does not upload game files, profiles or your library list. Co-op comparisons are local.
- **Uninstalling:** exit WaW before closing the launcher. Delete the extracted folder or shortcut. Optional data cleanup and troubleshooting are in [Guide.txt](docs/Guide.txt). Do not delete your game profiles or map folders.

## Build from source

Download and extract the [source](https://github.com/Trisadox/Summoning-Key/archive/refs/heads/main.zip). On Windows with .NET Framework 4.8 installed, open the extracted folder and double-click **`build.cmd`**. The launcher is written to **`dist\Summoning Key.exe`**. No NuGet restore, Python, game files or SDK are required for this build.

From PowerShell in the repository root:

```powershell
.\build.cmd test
# Optional: verify the live UGX catalog and artwork hosts.
.\dist\Checks.exe --ugx
```

Close WaW for the install test. Tests use temporary folders, a test window and simulated map files, not a real game session. The screenshot above comes from the fixture library. See [Building the mod helpers](docs/Building.md) for optional regeneration and ZIP packaging.

## Credits

Launcher and custom helpers by [Trisadox](https://github.com/Trisadox). The compiled helpers are free **New Game Materials** for use only with a retail copy of World at War, subject to the game's and Mod Tools' terms. No game executable, SDK, third-party installer, custom map, downloaded gallery or private settings are distributed. UGX metadata links back to the community authors; maps and images belong to their respective creators. The optional Backrooms friend bundle mentioned in the guide is separate from this release.
