# Building Summoning Key

Run `.\build.cmd test` from the root on Windows. The .NET Framework compiler reads `src\build.rsp`, which includes the icon, generated covers, release index and compiled helper mods. `dist` is disposable. The launcher does not require an installed SDK. No secrets or GitHub login are needed to compile it.

The optional recorder loads the installed 64-bit OBS Studio 32 runtime in a separate worker. No OBS binaries are bundled. Run `Checks.exe --obs` from an empty output directory to exercise the automatic encoder with default settings. It writes two timestamped `test *.mkv` files from synthetic color cards, without capturing the desktop. Expect about 2.7 and 1.2 seconds of 1440p60 video with AAC. The first clip changes from red to green; the white pause card must be absent. A simulated `fast_restart` changes the snapshot server-count bit without rewinding the clock, and the second clip is blue. Use **Recording → Test clip** to test custom settings. The offline suite covers profile persistence, encoder mapping, invalid input, restart detection and continuous recording.

`SoloState` is specific to the 32-bit Steam 1.7 SP executable. Its read-only timing fields follow the [T4M client layout](https://github.com/JBShady/T4M-Enhanced/blob/master/t4m/include/cod/structs.hpp) and the [WaW level name used by LiveSplit](https://github.com/streetbackguy/AutoSplitterV2/blob/master/CODWorldAtWar.asl). Verify the layout and actual transitions before supporting another build.

## Optional source assets

`PerkVisibility.cs` handles only unsigned PC T4 version 387 fastfiles, with a 384 MiB limit on both the file and expanded zone. The 32-bit [T4 XModel layout](https://github.com/Laupetin/OpenAssetTools/blob/main/src/Common/Game/T4/T4_Assets.h) contains four 28-byte LOD slots. Only the last populated distance of a validated vending machine is extended. The tests use synthetic zones; never include a player's mod files or temporary backups in a release.

The normal build uses the included outputs. Rebuilding them is only necessary when modifying the underlying scripts.

- `src\camera.gsc` and `src\camera.py` produce the original-map solo camera and map-specific weapon settings. The weapon archives contain settings, not models, textures or animations. Nacht uses the base game's definitions.
- `src\summoning_key_quit.menu` and `src\build_quit.py` produce the T4M solo extension: the quit confirmation, plus the stock account screen with a solo map start added. Do not install it permanently in a map.
- `src\ugx.tsv` is a snapshot of public WaW release titles, forum links, authors and original post dates. `python .\src\index_ugx.py` refreshes the snapshot. It contacts UGX, not download mirrors. The app checks recent releases independently.
- Run `.\dist\Checks.exe --refresh` to open a temporary, hidden Browse maps window and check automatic updates from all four sources and the newest COD Repo result without downloading map packages. COD Repo uses the WaW WordPress category in publication and modification order, with the WaW directory as a fallback. The snapshot retains historical view counts because the new feed omits them.
- `src\maps.tsv` contains public directory metadata, not map files or downloaded artwork. After `.\build.cmd test`, use `.\dist\Checks.exe --browse` to exercise the live preview and records refresh with a temporary library. To rebuild the additional directory snapshot, run the following from the repository root. Each source must finish successfully before replacing the snapshot:

```powershell
Push-Location .\dist
try {
    $sources = 'Call of Duty Repo','ZombieModding','Zombies World Records'
    foreach ($source in $sources) {
        .\Checks.exe --index-maps $source
        if ($LASTEXITCODE) { throw "Failed to index $source" }
    }
    $rows = foreach ($source in $sources) { Get-Content -LiteralPath "$source.tsv" -Encoding UTF8 }
    [IO.File]::WriteAllLines((Resolve-Path '..\src\maps.tsv').Path, [string[]]$rows, [Text.UTF8Encoding]::new($false))
} finally { Pop-Location }
.\build.cmd test
```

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

## Automatic install helper

Automatic install uses the unmodified x64 [7-Zip 26.06](https://www.7-zip.org/) command line by Igor Pavlov. It is a separate executable, not registered systemwide. The launcher checks the two helper binaries before using them. The following PowerShell commands use the [WinGet manifest](https://github.com/microsoft/winget-pkgs/blob/master/manifests/7/7zip/7zip/26.06/7zip.7zip.installer.yaml) checksum and Windows tar. Run from the repository root before `.\build.cmd test` to include the installer tests.

```powershell
$package = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
try {
    Invoke-WebRequest -UseBasicParsing 'https://github.com/ip7z/7zip/releases/download/26.06/7z2606-x64.exe' -OutFile $package
    if ((Get-FileHash -LiteralPath $package).Hash -ne '9B697F65ECC2D9B0152F5EE96D72DDE522A7827690349D9307935DACF40F42EC') { throw '7-Zip checksum mismatch' }
    New-Item -ItemType Directory -Force -Path '.\dist\7zip' | Out-Null
    tar.exe -xf $package -C '.\dist\7zip' 7z.exe 7z.dll License.txt
    if ($LASTEXITCODE) { throw 'Could not extract the 7-Zip helper' }
} finally {
    if (Test-Path -LiteralPath $package) { Remove-Item -LiteralPath $package }
}
```

Keep `7zip\License.txt` with the helper (GNU LGPL, BSD and unRAR terms). [Corresponding 7-Zip source](https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z). If distributing the helper, provide its matching source and license alongside your release.

## Package a Windows release

Use a clean checkout. Do not package previews, `Checks.exe`, developer backups, installed maps, downloaded screenshots, local game data, configuration files, or the SDK.

For README screenshots, use an installation with the game and gallery artwork available. From `dist`, run `.\Checks.exe --screenshots bcast winter` (replace `bcast` with an installed map ID and `winter` with the desired search). This opt-in command renders the actual library to `LibraryPreview.png` and waits for the map browser's normal source preview before saving `CatalogPreview.png`. It can refresh the public catalog and cache. Review both images for accurate artwork and private information before copying them to `docs\library.png` and `docs\browse.png`. Credit the selected releases in the README. The offline test fixture `Preview.png` is not a release screenshot.

Run this from the root after adding the helper and passing `.\build.cmd test`. This includes the matching 7-Zip source inside the ZIP so players only need one file.

```powershell
$ErrorActionPreference = 'Stop'
$source = '.\dist\7zip\7z2606-src.7z'
Invoke-WebRequest -UseBasicParsing 'https://github.com/ip7z/7zip/releases/download/26.06/7z2606-src.7z' -OutFile $source
if ((Get-FileHash -LiteralPath $source).Hash -ne 'E0364D39E8208557D939472C9A12D02ED1C12F45CA402E3B408BCAA63B36DD93') { throw '7-Zip source checksum mismatch' }
$allowed = '7z.exe','7z.dll','License.txt','7z2606-src.7z'
if (Compare-Object $allowed (Get-ChildItem -LiteralPath '.\dist\7zip' -Force).Name) { throw 'Unexpected helper folder contents' }
$files = 'Summoning Key.exe','Start Here.txt','Guide.txt','SummoningKey.ico','7zip'
$paths = $files | ForEach-Object { Join-Path 'dist' $_ }
$zip = 'Summoning-Key-Windows.zip'
Compress-Archive -LiteralPath $paths -DestinationPath $zip
$hash = (Get-FileHash -Algorithm SHA256 $zip).Hash.ToLowerInvariant()
"$hash  $zip" | Set-Content -LiteralPath "$zip.sha256" -Encoding ASCII
```

The public release should include the checksum, creator credit and the notice **THIS MATERIAL IS NOT MADE OR SUPPORTED BY ACTIVISION.**
