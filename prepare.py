"""Only publish date-checked menu text and public restaurant links."""
import json, re, datetime as dt
from pathlib import Path
from urllib.request import urlopen
from zoneinfo import ZoneInfo
now=dt.datetime.now(ZoneInfo("Asia/Seoul"))
today=now.date().isoformat()
channels=['donto','_aKxdLs','_gdqxdn','_Bxebxon']
def valid(v,i):
    if not isinstance(v,dict) or v.get('date')!=today or not isinstance(v.get('menu'),str) or not 0<len(v['menu'])<900:return False
    rule=r'https://www\.instagram\.com/donto_gasan/(?:p/[A-Za-z0-9_-]+/)?' if i==0 else r'https://pf\.kakao\.com/'+channels[i]+r'/[0-9]+'
    return bool(re.fullmatch(rule,v.get('post','')))
assert valid(dict(date=today,menu='테스트',post='https://www.instagram.com/donto_gasan/'),0)
assert not valid(dict(date='2000-01-01',menu='테스트',post='https://www.instagram.com/donto_gasan/'),0)
rows=json.loads(Path('menus.json').read_text())
assert len(rows)==4
old=[None]*4
try:
    with urlopen('https://szzelln.github.io/gasan-lunch-menus/today.json',timeout=10) as r:
        cached=json.load(r)
        if cached['date']==today and len(cached['list'])==4:old=cached['list']
except Exception as e:print('No usable cache',type(e).__name__)
for i,v in enumerate(rows):
    if not valid(v,i): rows[i]=old[i] if valid(old[i],i) else None
    elif valid(old[i],i) and old[i]['post']==v['post'] and len(old[i]['menu'].split(' · '))>len(v['menu'].split(' · ')):rows[i]=old[i]
if not any(rows):raise SystemExit('No verified menus yet. Retain last deployment; clients hide past dates.')
doc=dict(date=today,checked=now.strftime('%H:%M'),list=rows)
Path('site/today.json').write_text(json.dumps(doc,ensure_ascii=False),encoding='utf8')
print('STATUS public menus', [bool(v) for v in rows])
