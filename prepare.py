"""Only publish date-checked menu text and public restaurant links."""
import json, os, re, sys, datetime as dt
from pathlib import Path
from urllib.request import urlopen
from zoneinfo import ZoneInfo
from collect import correct_menu

def version_download(site):
    import shutil
    import hashlib
    release = json.loads((site / "release.json").read_text())
    parts = [str(int(n)) for n in release["version"].split(".")]
    version = ".".join(parts[:3] if parts[-1] == "0" else parts)
    archive = site / "GasanLunch-Windows.zip"
    shutil.copyfile(archive, site / "JikdingGeupsikpyo-Windows.zip")
    digest = hashlib.sha256(archive.read_bytes()).hexdigest()[:12]
    name = f"JikdingGeupsikpyo-Windows-{version}-{digest}.zip"
    shutil.copyfile(archive, site / name)
    page = site / "index.html"
    html = page.read_text(encoding="utf8")
    old = 'href="./JikdingGeupsikpyo-Windows.zip" download>Windows 앱 다운로드'
    new = f'href="./{name}" download="직딩급식표-Windows-{version}.zip">Windows 앱 다운로드 · v{version}'
    if old not in html:
        raise ValueError("Windows download link missing")
    page.write_text(html.replace(old, new), encoding="utf8")
now=dt.datetime.now(ZoneInfo("Asia/Seoul"))
today=now.date().isoformat()
channels=['donto','_aKxdLs','_gdqxdn','_Bxebxon']
def valid(v,i,day=today):
    if not isinstance(v,dict) or v.get('date')!=day or not isinstance(v.get('menu'),str) or not 0<len(v['menu'])<900:return False
    rule=r'https://www\.instagram\.com/donto_gasan/p/[A-Za-z0-9_-]+/' if i==0 else r'https://pf\.kakao\.com/'+channels[i]+r'/[0-9]+'
    return bool(re.fullmatch(rule,v.get('post','')))
assert not valid(dict(date=today,menu='테스트',post='https://www.instagram.com/donto_gasan/'),0)
assert not valid(dict(date='2000-01-01',menu='테스트',post='https://www.instagram.com/donto_gasan/'),0)
feed = os.getenv('MENU_FEED_URL', 'https://lunch-menus-27257.web.app/today.json')
if __name__ == '__main__' and sys.argv[1:] == ['--preserve-feed']:
    with urlopen(feed, timeout=15) as response:
        if response.geturl() != feed:
            raise ValueError('Expected direct feed')
        raw = response.read()
    current = json.loads(raw)
    if current.get('date') != today or len(current['list']) != len(channels) or not any(current['list']):
        raise ValueError('No current feed to preserve')
    Path('site/today.json').write_bytes(raw)
    version_download(Path('site'))
    raise SystemExit(0)
rows=json.loads(Path('menus.json').read_text())
assert len(rows)==4
old=[None]*4
try:

    with urlopen(feed,timeout=10) as r:
        cached=json.load(r)
        if cached['date']==today and len(cached['list'])==4:old=cached['list']
except Exception as e:print('No usable cache',type(e).__name__)
for i,v in enumerate(rows):
    if i==0:
        if not valid(v,i):rows[i]=None
        continue
    if not valid(v,i): rows[i]=old[i] if valid(old[i],i) else None
    elif valid(old[i],i) and old[i]['post']==v['post'] and len(old[i]['menu'].split(' · '))>len(v['menu'].split(' · ')):
        rows[i]={**v,'menu':old[i]['menu']}

tomorrow=(now.date()+dt.timedelta(days=1)).isoformat()
ahead=json.loads(Path('tomorrow.json').read_text(encoding='utf8'))
assert len(ahead)==4
ahead=[v if valid(v,i,tomorrow) else None for i,v in enumerate(ahead)]
verified=json.loads(Path('verified.json').read_text(encoding='utf8'))
for day, meals in ((today, rows), (tomorrow, ahead)):
    for i, row in enumerate(meals):
        key = 'donto' if i == 0 else channels[i]
        checked = verified.get(day, {}).get(key, {})
        if row and checked.get('post') == row['post'] and (
                'slide' not in checked or checked['slide'] == row.get('slide')):
            row.update({field: checked[field] for field in ('menu', 'dinner') if field in checked})
        elif row is None and i != 0 and valid({**checked, 'date': day}, i, day):
            row = meals[i] = {**checked, 'date': day}
        if row:
            for meal in ('menu', 'dinner'):
                if meal in row:
                    row[meal] = correct_menu(row[meal], i)
if not any(rows):
    raise ValueError('No current menus, keeping published feed')
doc=dict(date=today,checked=now.strftime('%H:%M'),list=rows,tomorrow=ahead)
Path('site/today.json').write_text(json.dumps(doc,ensure_ascii=False),encoding='utf8')
print('STATUS public menus', [bool(v) for v in rows])
version_download(Path("site"))
