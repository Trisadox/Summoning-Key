"""Build a single confirmation menu using the locally installed WaW SDK."""
from pathlib import Path
import subprocess
import zlib

root = Path('build').resolve()
out = Path(__file__).resolve().parent
source = root/'zone_source'
menu = root/'raw/ui/deadair_quit.menu'
zone = source/'mod_ex.csv'
ignore = source/'english/assetlist/deadair_shared.csv'
target = root/'zone/english/mod_ex.ff'
if any(p.exists() for p in (menu, zone, ignore, target)):
    raise FileExistsError('SDK staging file already exists')
try:
    menu.write_bytes((out/menu.name).read_bytes())
    shared = (ignore.parent/'common.csv').read_bytes().splitlines()
    ignore.write_bytes(b'\r\n'.join(row for row in shared if row != b'menu,popup_nosave_quit')+b'\r\n')
    zone.write_bytes(b'ignore,code_post_gfx\r\nignore,deadair_shared\r\nmenufile,ui/deadair_quit.menu\r\n')
    subprocess.run([str(root/'bin/linker_pc.exe'),'-nopause','-language','english','mod_ex'],
                   cwd=root/'bin',check=True)
    data = target.read_bytes()
    body = zlib.decompress(data[12:])
    assert all(s in body for s in (b'popup_nosave_quit',b'deadair_quit\0',b'Quit to desktop',b'disconnect'))
    (out/'solo_quit.ff').write_bytes(data)
finally:
    for path in (menu, zone, ignore, target):
        path.unlink(missing_ok=True)
