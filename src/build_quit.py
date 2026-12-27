"""Build the solo launch and quit menus using the locally installed WaW SDK."""
from pathlib import Path
import subprocess
import zlib

root = Path('build').resolve()
out = Path(__file__).resolve().parent
source = root/'zone_source'
menu = root/'raw/ui/summoning_key_quit.menu'
profile = root/'raw/ui/summoning_key_profile.menu'
stock = root/'raw/ui/playerprofile.menu'
zone = source/'mod_ex.csv'
ignore = source/'english/assetlist/summoning_key_shared.csv'
target = root/'zone/english/mod_ex.ff'

# The account screen opens over the main menu, so it is where a solo launch ends up
# if its map command was lost or the map dropped out before the player connected.
# State 1: not attempted. State 2: attempted once. sk_go clears itself, so the normal
# start and this one cannot both load the map.
RESUME = '''
            execNow "set sk_run 0";
            execNowOnDvarIntValue sk_state 2 "set sk_run 1";
            execNowOnDvarIntValue sv_running 1 "set sk_run 0";
            execNowOnDvarIntValue cl_ingame 1 "set sk_run 0";
            execNowOnDvarIntValue hud_showStance 0 "set sk_run 0";
            execOnDvarIntValue sk_state 1 "wait 180; vstr sk_go";
            execOnDvarIntValue sk_run 1 "wait 60; vstr sk_again";
'''


def profile_menu():
    """Return the stock account screen with the solo start added to its onOpen."""
    text = stock.read_text('latin-1').replace('\r\n', '\n')
    end = text.index('profile_create_popmenu, 5')
    text = text[:text.rindex('menuDef', 0, end)]
    text = text[:text.rindex('}')+1]+'\n}\n'
    head, body = text.split('onOpen', 1)
    before, after = body.split('{', 1)
    return head+'onOpen'+before+'{'+RESUME+after


if any(p.exists() for p in (menu, profile, zone, ignore, target)):
    raise FileExistsError('SDK staging file already exists')
try:
    menu.write_bytes((out/menu.name).read_bytes())
    profile.write_text(profile_menu(), 'latin-1')
    shared = (ignore.parent/'common.csv').read_bytes().splitlines()
    ignore.write_bytes(b'\r\n'.join(row for row in shared if row != b'menu,popup_nosave_quit')+b'\r\n')
    zone.write_bytes(b'ignore,code_post_gfx\r\nignore,summoning_key_shared\r\n'
                     b'menufile,ui/summoning_key_quit.menu\r\nmenufile,ui/summoning_key_profile.menu\r\n')
    subprocess.run([str(root/'bin/linker_pc.exe'),'-nopause','-language','english','mod_ex'],
                   cwd=root/'bin',check=True)
    data = target.read_bytes()
    body = zlib.decompress(data[12:])
    assert all(s in body for s in (b'popup_nosave_quit',b'sk_quit\0',b'Quit to desktop',b'disconnect',
                                   b'player_profile\0',b'vstr sk_go',b'vstr sk_again',b'openPlayerProfileOpenCallback'))
    (out/'solo_quit.ff').write_bytes(data)
finally:
    for path in (menu, profile, zone, ignore, target):
        path.unlink(missing_ok=True)
