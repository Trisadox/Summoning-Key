"""Build the WaW solo camera mod with the installed Treyarch map tools."""
from pathlib import Path
import re
import subprocess
import zipfile
import zlib

sdk = Path('build').resolve()
out = Path(__file__).resolve().parent


# Some shared weapon IDs reference different models in each map's fastfile.
# Change only the model references, not the weapon's stats or animation settings.
models = {
    'prototype': {},
    'asylum': {
        'panzerschrek_zombie': ('ger_panzerschreck_at', 'ger_panzerschreck_at'),
        'm1garand_gl_zombie': ('usa_m1garand_rifle_grenade_mount', 'usa_m1garand_rifle_grenade'),
        'm7_launcher_zombie': ('usa_m1garand_rifle_grenade', 'usa_m1garand_rifle_grenade'),
    },
    'sumpf': {'panzerschrek_zombie': ('ger_panzerschreck_at', 'ger_panzerschreck_at')},
    'factory': {
        'ptrs41_zombie': ('zombie_ptrs41', 'zombie_ptrs41'),
        'm2_flamethrower_zombie': ('zombie_flamethrower', 'zombie_flamethrower'),
    },
}


def weapon_settings(level, shipped):
    required = set()
    pending = {'nazi_zombie_'+level}
    seen = set()
    while pending:
        zone = pending.pop()
        seen.add(zone)
        manifest = (sdk/'zone_source'/(zone+'.csv')).read_text(errors='replace')
        pending.update(set(re.findall(r'^include,(\w+)', manifest, re.M))-seen)
        required.update(re.findall(r'^weapon,sp/(\w+)', manifest, re.M))
    # The SDK's shared list also names equipment absent from the older maps.
    if level != 'factory':
        required.difference_update(('zombie_bowie_flourish', 'zombie_knuckle_crack'))
    if level == 'prototype':
        required.discard('mine_bouncing_betty')
        required = {n for n in required if not n.startswith('zombie_perk_bottle_')}
    if not models[level].keys() <= required:
        raise ValueError('Unexpected weapon list for '+level)
    names = (required-shipped) | models[level].keys()
    if level == 'prototype':
        if names:
            raise ValueError('Nacht requires additional weapon files: '+str(names))
        return
    with zipfile.ZipFile(out/('camera_'+level+'.iwd'),'w') as archive:
        for name in sorted(names):
            path = 'weapons/sp/'+name
            data = (sdk/'raw'/path).read_bytes()
            if not data.startswith(b'WEAPONFILE\\'):
                raise ValueError('Invalid weapon settings: '+name)
            if name in models[level]:
                gun, world = models[level][name]
                fields = data.split(b'\\')
                fields[fields.index(b'gunModel')+1] = ('viewmodel_'+gun).encode()
                fields[fields.index(b'worldModel')+1] = ('weapon_'+world).encode()
                data = b'\\'.join(fields)
            archive.writestr(zipfile.ZipInfo(path), data, zipfile.ZIP_DEFLATED)
    print(level, 'weapon settings:',len(names))


shipped = set()
for bank in (sdk/'main').glob('*.iwd'):
    with zipfile.ZipFile(bank) as archive:
        shipped.update(p.lower().split('/')[-1] for p in archive.namelist() if p.lower().startswith('weapons/sp/'))
if not shipped:
    raise RuntimeError('Missing WaW main weapon archives')
for level in models:
    weapon_settings(level, shipped)
raw = sdk/'raw/maps/_callbacksetup.gsc'
csv = sdk/'zone_source/mod.csv'
ff = sdk/'zone/english/mod.ff'
hook = (out/'camera.gsc').read_bytes()
stock = raw.read_bytes()
connect = b'CodeCallback_PlayerConnect()\n{'
text = stock.replace(b'\r\n',b'\n')
assert text.count(connect) == 1
text = text.replace(connect, connect+b'\n\tself thread deadair_camera();')+b'\n'+hook
config = csv.read_bytes() if csv.exists() else None
old = ff.read_bytes() if ff.exists() else None
try:
    raw.write_bytes(text)
    csv.write_bytes(b'rawfile,maps/_callbacksetup.gsc\r\n')
    result = subprocess.run([str(sdk/'bin/linker_pc.exe'),'-nopause','-language','english','mod'],
                            cwd=sdk/'bin',stdout=subprocess.PIPE,stderr=subprocess.STDOUT,check=True)
    print(result.stdout.decode(errors='replace')[-400:])
    assert b'ERROR:' not in result.stdout and b'save...done.' in result.stdout
    assert text in zlib.decompress(ff.read_bytes()[12:])
    (out/'camera.ff').write_bytes(ff.read_bytes())
finally:
    raw.write_bytes(stock)
    for path,backup in ((csv,config),(ff,old)):
        if backup is None:
            path.unlink(missing_ok=True)
        else:
            path.write_bytes(backup)
