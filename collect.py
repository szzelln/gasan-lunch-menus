"""Fetch publicly listed menus only. Never use a personal login or cookies."""
import datetime as dt
import io, re, subprocess, concurrent.futures, requests, json, time
from bs4 import BeautifulSoup
from PIL import Image,ImageOps
from zoneinfo import ZoneInfo
KST=ZoneInfo('Asia/Seoul')
TODAY=dt.datetime.now(KST).date()
KEYS=['donto','_aKxdLs','_gdqxdn','_Bxebxon']
def get(url):
    for attempt in range(2):
        try:
            r=requests.get(url,timeout=12)
            r.raise_for_status()
            return r
        except requests.RequestException:
            if attempt: raise
            time.sleep(2)

def dated(s):
    s=re.sub(r'\s+','',s)
    m=re.search(r'(?<!\d)(\d{1,2})[월/.](\d{1,2})(?!\d)',s)
    return m and tuple(map(int,m.groups()))==(TODAY.month,TODAY.day)

def item(menu,post):
    return dict(date=TODAY.isoformat(),menu=menu,post=post)

def donto():
    soup=BeautifulSoup(get('https://xn--2e0bl1s.kr/cafeterias').content,'html.parser')
    for a in soup.find_all('a'):
        t=' '.join(a.stripped_strings)
        if '돈토' not in t: continue
        print("Donto",t[:45])
        if not dated(t) or '샘플' in t:continue
        m=re.search(r'메뉴\s*(.+?)\s*돈토',t)
        if m and 4<=m[1].count('/')<=25:
            link='https://www.instagram.com/donto_gasan/'
            try:
                prior=get('https://gasan-lunch.steeplilac128.chatgpt.site/api/today').json()['list'][0]
                if prior and prior['date']==TODAY.isoformat() and re.fullmatch(r'https://www\.instagram\.com/donto_gasan/p/[A-Za-z0-9_-]+/',prior['post']):
                    link=prior['post']
            except Exception: pass
            return item(' · '.join(re.split(r'\s*[/,]\s*',m[1])),link)

def ocr(im,rect,scale=1,mode=6):
    im=im.crop(tuple(round(c*im.size[i%2]) for i,c in enumerate(rect)))
    im=ImageOps.autocontrast(im.convert('L'))
    if scale!=1:im=im.resize((int(im.width*scale),int(im.height*scale)),Image.Resampling.LANCZOS)
    buf=io.BytesIO()
    im.save(buf,format='PNG')
    return subprocess.check_output(['tesseract','stdin','stdout','-l','kor','--psm',str(mode)],input=buf.getvalue(),timeout=50).decode().strip()

def kakao(i):
    k=KEYS[i]
    for p in get('https://pf.kakao.com/rocket-web/web/profiles/'+k+'/posts').json()['items'][:4]:
        if p.get('status')!='published' or p.get('is_private') or p.get('unlisted'):continue
        age=(TODAY-dt.datetime.fromtimestamp(p['published_at']/1000,KST).date()).days
        media=p.get('media',[])
        if age not in (0,1) or not media:continue
        caption=' '.join(str(c.get('v','')) for c in p.get('contents',[]) if c.get('t')=='text')
        if i==3 and (age or len(media)!=1 or not dated(caption)):continue
        url=media[0]['url']
        if not re.match(r'^https://[\w.-]+\.kakaocdn\.net/',url):continue
        im=Image.open(io.BytesIO(get(url).content)).convert('RGB')
        post='https://pf.kakao.com/'+k+'/'+str(int(p['id']))
        if i==1:
            x=None
            for pos in [0,.5]:
                title=ocr(im,(pos+.01,.123,pos+.49,.208),1,7)
                print('Kakao',i,repr(title))
                if dated(title) and '점심' in title.replace(' ',''):x=pos;break
            if x is None:continue
            text=ocr(im,(x+.004,.225,x+.496,.79))
        elif i==2:
            title=ocr(im,(0,0,1,.135),1,7)
            print('Kakao',i,repr(title))
            if not dated(title):continue
            text=ocr(im,(0,.14,1,.739))
        else:
            if abs(im.width/im.height-4/3)>.09:continue
            text=ocr(im,(.168,.535,.35,.775),3)
            # Split the lunch column from the adjacent dinner card.

            alternative=ocr(im,(.167,.536,.35,.774),2,11)

            # Check the second pass against the clearer high-resolution print.
            if '비점' in alternative and '돼지괄비찌' in text:
                alternative=alternative.replace('비점','돼지갈비찜')
            if len(re.findall('[가-힣]',alternative))>len(re.findall('[가-힣]',text)): text=alternative
        print('Kakao meal',i,post)
        lines=[re.sub(r'\s','',line) for line in text.splitlines()]
        lines=[x.replace("배주김지","배추김치").replace("샐러드,과일음료","샐러드,과일,음료") for x in lines]
        corrections={"뤄지콩나물국":"김치콩나물국","럼지콩나물국":"김치콩나물국","돼지괄비찌":"돼지갈비찜",
         "정포묵재귀가루무짐":"청포묵채김가루무침","세발나물잠깨6무짐":"세발나물참깨무침",
         "알타리김지":"알타리김치","오징어조무침":"오징어초무침","통들께":"통들깨","젖갈류":"젓갈류","김지콩나물국":"김치콩나물국","돼지갈비찍":"돼지갈비찜",
         "과리매주리알":"꽈리메추리알","오징어조무짐":"오징어초무침","잔지국수":"잔치국수",
         "정포묵재김가루무짐":"청포묵채김가루무침","강타리그지":"알타리김치"}
        foods=[]
        for x in lines:
            x=x.strip(",:;|.ㅣ").replace(".",", ")
            if x.startswith('(') and ')' not in x:x=x[1:]
            for wrong,right in corrections.items():x=x.replace(wrong,right)
            if 2<=len(x)<40 and re.fullmatch(r'[가-힣0-9&/(),+ ]+',x) and re.search('[가-힣]{2}',x):
                foods.append(x)
        if i==3 and '그린샐러드' in foods and '알타리김치' in foods: foods.sort(key=lambda s:s=='알타리김치')
        if len(foods)>=4:return item(' · '.join(foods).replace('&',' & ').replace(',', ' · ') if i==1 else ' · '.join(foods),post)

def collect(i):
    try:return kakao(i) if i else donto()
    except Exception as e:print('ERROR',i,type(e).__name__)
if __name__=='__main__':
    with concurrent.futures.ThreadPoolExecutor(4) as pool: rows=list(pool.map(collect,range(4)))
    print('RESULT',[bool(x) for x in rows])
    with open('menus.json','w') as file:json.dump(rows,file,ensure_ascii=False)



