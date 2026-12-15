"""Authenticated publication. The signing secret is only bound to this step."""
import base64, datetime as dt, json, os, time, urllib.request
from zoneinfo import ZoneInfo
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric import padding

url="https://gasan-lunch.steeplilac128.chatgpt.site"
today=dt.datetime.now(ZoneInfo('Asia/Seoul')).date().isoformat()
with open('menus.json') as src: rows=json.load(src)
assert len(rows)==4
if not any(rows):
    print('STATUS no verifiable menus at this time')
    raise SystemExit(0)
# Preserve a longer same-day transcription for the exact same photo.
with urllib.request.urlopen(url+'/api/today',timeout=15) as response:
    prior=json.load(response)['list']
for i,v in enumerate(rows):
    if not v:continue
    old=prior[i]
    if old and old.get('menu') and old.get('post')==v['post'] and old.get('date')==today and len(old['menu'].split(' · '))>len(v['menu'].split(' · ')):
        print('STATUS keeping more complete same-day text',i)
        v['menu']=old['menu']
key=serialization.load_pem_private_key(os.environ.pop("LUNCH_SIGNER").encode(),password=None)
def send(values):
    body=json.dumps(dict(date=today,ts=int(time.time()*1000),list=values),ensure_ascii=False).encode()
    sig=base64.b64encode(key.sign(body,padding.PKCS1v15(),hashes.SHA256())).decode()
    req=urllib.request.Request(url+'/publish',body,headers={'X-Lunch-Source':'actions','X-Lunch-Signature':sig,'Content-Type':'application/json'})
    with urllib.request.urlopen(req,timeout=15) as response:return json.load(response)

if os.getenv('TEST_PROFILE_LINK')=='yes' and rows[0]:
    profile=dict(rows[0],post='https://www.instagram.com/donto_gasan/')
    print('STATUS public profile accepted:',0 in send([profile,None,None,None])['updated'])
for attempt in range(3):
    try:
        result=send(rows)
        print('STATUS saved',result)
        with urllib.request.urlopen(url+'/api/today',timeout=15) as response:saved=json.load(response)
        assert saved['date']==today
        for i,row in enumerate(rows):
            if not row:continue
            assert i in result['updated'] and any(v and v.get('source')=='actions' and all(v.get(k)==row[k] for k in ('menu','post','date')) for v in saved['list'])
        print('STATUS verified',sum(map(bool,rows)))
        break
    except Exception as exc:
        print('ERROR',type(exc).__name__,getattr(exc,'code',''))
        if attempt==2:raise
        time.sleep(5)


