# Building Summoning Key

Run `.\build.cmd test` from the root on Windows. The .NET Framework compiler reads `src\build.rsp`, which includes the icon, generated covers, release index and compiled helper mods. `dist` is disposable. The launcher does not require an installed SDK. No secrets or GitHub login are needed to compile it.

## Optional source assets

The normal build uses the included outputs. Rebuilding them is only necessary when modifying the underlying scripts.

- `src\camera.gsc` and `src\camera.py` produce the original-map solo camera and map-specific weapon settings. The weapon archives contain settings, not models, textures or animations. Nacht uses the base game's definitions.
- `src\deadair_quit.menu` and `src\build_quit.py` produce the T4M solo confirmation extension. Do not install it permanently in a map.
- `src\ugx.tsv` is a snapshot of public WaW release titles, forum links and authors. `python .\src\index_ugx.py` refreshes the snapshot. It contacts UGX, not download mirrors. The app checks recent releases independently.

For the two mod builders, use Python 3.9+ and a **disposable working copy** of the official WaW PC Mod Tools with the game data and patches through Mod Tools 1.4. The SDK is **not included**. Its license applies; these are noncommercial mods, not a standalone game. The helpers use the English linker. Place the prepared working copy under `build` in the repository root, not in `src` or `dist`. The layout includes:

```text
build\
  bin\linker_pc.exe
  raw\maps\_callbacksetup.gsc
  raw\weapons\sp\
  raw\ui\
  main\*.iwd
  zone_source\english\assetlist\common.csv
  zone_source\english\assetlist\code_post_gfx.csv
  zone_source\nazi_zombie_*.csv
  zone\english\
```

The scripts stage temporary SDK files and restore them in `finally` blocks. Keep backups; do not run them concurrently or point them at a live game or an in-progress map. Close SDK tools first.

```powershell
python .\src\camera.py
python .\src\build_quit.py
.\build.cmd test
```

## Package a Windows release

Use a clean checkout. After successful checks, package **only** the following files. Do not include `Checks.exe`, developer backups, installed maps, downloaded screenshots, local game data, configuration files, or the SDK.

```powershell
$files = 'Summoning Key.exe','Start Here.txt','Guide.txt','SummoningKey.ico'
$paths = $files | ForEach-Object { Join-Path 'dist' $_ }
Compress-Archive -LiteralPath $paths -DestinationPath 'Summoning-Key-Windows.zip'
Get-FileHash -Algorithm SHA256 'Summoning-Key-Windows.zip'
```

The public release should include the checksum, creator credit and the notice **THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.**
