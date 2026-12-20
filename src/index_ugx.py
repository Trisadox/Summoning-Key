"""Refresh the bundled public WaW release index. No installer downloads."""
import html
import re
from pathlib import Path
from time import sleep
from urllib.request import Request, urlopen

base = 'https://www.ugx-mods.com/forum/'
rows = {}
for board in ('ugx-team-releases/18/', 'map-releases/29/'):
    offset = last = 0
    while offset <= last:
        url = base+board+(str(offset) if offset else '')
        request = Request(url, headers={'User-Agent':'Mozilla/5.0 SummoningKey/1.0'})
        with urlopen(request, timeout=20) as response:
            page = response.read(2_000_000).decode('utf-8', errors='replace')
        if offset == 0:
            pages = re.findall(r'href="'+re.escape(base+board)+r'(\d+)"',page)
            last = max([0]+[int(n) for n in pages])
        assert last <= 2000
        topics = re.findall(r'class="subject-topic-link"><a href="([^"]+)">([^<]+)</a></h3>.{0,300}?class="sub_info">by <a [^>]+>([^<]+)</a>',page,re.S)
        if not topics:
            raise ValueError('No releases parsed from '+url)
        for link,title,author in topics:
            if re.fullmatch(re.escape(base+board)+r'[a-z0-9-]+/\d+/',link) and link.split('/')[-2] not in ('1173','2173','214'):
                rows[link]='\t'.join(' '.join(html.unescape(s).split()) for s in (link,title,author))
        offset += 20
        sleep(.65)
print(len(rows),'unique listings')
assert len(rows)>500
Path(__file__).with_name('ugx.tsv').write_text('\n'.join(rows.values())+'\n',encoding='utf-8')
