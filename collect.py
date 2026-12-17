"""Fetch publicly listed menus only. Never use a personal login or cookies."""
import datetime as dt
import io, re, subprocess, concurrent.futures, requests, json, time
from pathlib import Path
from functools import lru_cache
from PIL import Image,ImageOps
from zoneinfo import ZoneInfo
KST=ZoneInfo('Asia/Seoul')
TODAY=dt.datetime.now(KST).date()
KEYS=['donto','_aKxdLs','_gdqxdn','_Bxebxon']
# Use one fresh profile URL per run so both dates use the same Instagram snapshot.
INSTAGRAM_PROFILE=f'https://www.instagram.com/donto_gasan/embed/?_={time.time_ns()}'
@lru_cache(maxsize=32)
def get(url):
    for attempt in range(2):
        try:
            headers={'Cache-Control':'no-cache'} if url==INSTAGRAM_PROFILE else None
            r=requests.get(url,timeout=12,headers=headers)
            r.raise_for_status()
            return r
        except requests.RequestException:
            if attempt: raise
            time.sleep(2)

def dated(s,day=None):
    day=day or TODAY
    s=re.sub(r'\s+','',s)
    year=re.search(r'(\d{4})년',s)
    if year and int(year[1])!=day.year:return False
    m=re.search(r'(?<!\d)(\d{1,2})[월/.](\d{1,2})(?!\d)',s)
    return m and tuple(map(int,m.groups()))==(day.month,day.day)

def item(menu,post,day):
    return dict(date=day.isoformat(),menu=menu,post=post)

def instagram_posts():
    html=get(INSTAGRAM_PROFILE).text
    raw=re.search(r'"contextJSON"\s*:\s*',html)
    if not raw:raise ValueError('missing public profile')
    profile=json.loads(json.JSONDecoder().raw_decode(html,raw.end())[0])['context']
    if profile.get('username')!='donto_gasan':return
    for entry in profile['graphql_media']:
        post=entry['shortcode_media']
        if post.get('owner',{}).get('username')!='donto_gasan':continue
        yield post

def meal_lines(text,dinner=False):
    foods=[]
    found=False
    start=r'석식|DINNER|17:00' if dinner else r'중식|LUNCH|11:00'
    end=r'중식|LUNCH|셀프바|준비되어' if dinner else r'석식|DINNER|17:00|셀프라면|준비되어'
    for line in text.splitlines():
        line=re.sub(r'\s+','',line)
        if not found:
            found=bool(re.search(start,line,re.I))
            continue
        if re.search(end,line,re.I):break
        line=re.sub('^[^가-힣(0-9]+','',line).replace('메실차','매실차').replace('마늘쯤볶음','마늘쫑볶음')
        if 2<=len(line)<=36 and re.fullmatch(r'[가-힣0-9&/(),+]+',line) and re.search('[가-힣]{2}',line):
            foods.extend(line.split(','))
    return ' · '.join(filter(None,foods)) if (2 if dinner else 4)<=len(foods)<=20 else ''

def carousel(posts,day=None):
    day=day or TODAY
    # Pinned posts may precede the newest post. Choose before checking any photos.
    post=max(posts,key=lambda p:int(p['taken_at_timestamp']),default=None)
    if not post or not re.fullmatch(r'[A-Za-z0-9_-]+',post['shortcode']):return None
    print('Donto latest',post['shortcode'])
    edges=post.get('edge_sidecar_to_children',{}).get('edges') or [{'node':post}]
    for slide,edge in enumerate(edges[:20],1):
        node=edge['node']
        url=node.get('display_url','')
        if node.get('is_video') or not re.match(r'^https://[\w.-]+\.(?:cdninstagram\.com|fbcdn\.net)/',url):continue
        try:
            im=Image.open(io.BytesIO(get(url).content)).convert('RGB')
            title=ocr(im,(0,.03,1,.097),1,7)
            print('Donto title',post['shortcode'],slide,repr(title[:60]))
            if not dated(title,day) or not re.search(r'월\s*\d{1,2}\s*일',title):continue
            menu=meal_lines(ocr(im,(0,0,1,.69)))
            if menu:
                row=item(menu,'https://www.instagram.com/donto_gasan/p/'+post['shortcode']+'/',day)
                row['slide']=slide
                try:
                    dinner=meal_lines(ocr(im,(0,.56,1,1)),True)
                    if dinner:row['dinner']=dinner
                except (subprocess.SubprocessError,OSError):pass
                return row
        except Exception as exc:print('Donto image',slide,type(exc).__name__)
def donto(day):
    return carousel(instagram_posts(),day)

def ocr(im,rect,scale=1,mode=6):
    im=im.crop(tuple(round(c*im.size[i%2]) for i,c in enumerate(rect)))
    im=ImageOps.autocontrast(im.convert('L'))
    if scale!=1:im=im.resize((int(im.width*scale),int(im.height*scale)),Image.Resampling.LANCZOS)
    buf=io.BytesIO()
    im.save(buf,format='PNG')
    return subprocess.check_output(['tesseract','stdin','stdout','-l','kor','--psm',str(mode)],input=buf.getvalue(),timeout=50).decode().strip()

def yoon_line(line):
    line=re.sub(r'중[화회][미븨비]빔밥','중화비빔밥',line)
    line=re.sub(r'[계게]란[후부][락라][의이]','계란후라이',line)
    line=line.replace('등심당수육','등심탕수육').replace('전파래자반','건파래자반')
    line=re.sub(r'[짜짝][사샤][이의]무[짐침]','짜샤이무침',line)
    line=re.sub(r'무짐(?=$|[,/&+])','무침',line)
    line=re.sub(r'김지(?=$|[,/&+])','김치',line)
    return re.sub(r'/김치(?=$|,)', ',김치',line)

def correct_menu(text, restaurant):
    foods = []
    for food in text.split(' · '):
        if restaurant == 0:
            food = {'짝두기': '깍두기', '메츄리알곤약조림': '메추리알곤약조림'}.get(food, food)
            if not re.fullmatch(r'[가-힣0-9&/(),+ ]+', food):
                continue
        elif restaurant == 1:
            food = yoon_line(food).replace(',', ' · ')
        elif restaurant == 2:
            food = re.sub(r'(?<=/)세우[짓젓]$', '새우젓', food)
            food = {'양념잎지': '양념깻잎지',
                    '썩어된장찌게(감자, 두부)': '섞어된장찌개(감자, 두부)'}.get(food, food)
        foods.append(food)
    return ' · '.join(foods)

def casa_menu(media, post, day, caption=''):
    # Look at all photos, prioritizing the end of the album.
    selected = None
    dinner = None
    for slide, photo in reversed(list(enumerate(media, 1))):
        url = photo.get('url', '')
        if photo.get('type') != 'image' or not re.fullmatch(r'https://[\w.-]+\.kakaocdn\.net/.+', url):
            continue
        try:
            im = Image.open(io.BytesIO(get(url).content)).convert('RGB')
            for meal, left, right in [('석식', .395, .562), ('중식', .143, .313)]:
                if (meal == '중식' and selected) or (meal == '석식' and dinner):
                    continue
                label = ocr(im, (left+.025, .396, right-.022, .458), 3, 7)
                header = ocr(im, (left+.022, .503, right-.025, .534), 5, 7)
                label = re.sub(r'\s+', '', label + header)
                header = re.sub(r'(월\s*\d{1,2})2(?=\s*[월화수목금토일])', r'\1일', header)
                has_date = re.search(r'\d{1,2}\s*[월/.]\s*\d{1,2}', header)
                paired = meal == '중식' and dinner is not None and dinner[1] == slide
                if (meal not in label and not (meal == '중식' and '죠식' in label)
                        and not paired):
                    continue
                if has_date:
                    if not dated(header, day):
                        continue
                elif not paired and (not dated(caption, day) or '오늘의메뉴' not in re.sub(
                        r'\s+', '', ocr(im, (.34, .212, .7, .317), 2, 7))):
                    continue
                for scale, mode in [(4, 6), (3, 11)]:
                    text = ocr(im, (left, .533, right, .798), scale, mode)
                    foods = []
                    for raw in text.splitlines():
                        food = re.sub(r'\s+', '', raw).strip('.,:;|ㅣ')
                        if re.search('라면|아이스크림|원두|탄산|원산지|변경', food):
                            break
                        if (2 <= len(food) <= 28 and '월' not in food
                                and re.fullmatch(r'[가-힣&/(),+]+', food)):
                            foods.append(food)
                    if len(foods) >= 4:
                        break
                print('Casa candidate', slide, meal, 'date', bool(has_date), 'menu lines', len(foods))
                if len(foods) < 4:
                    continue
                print('Casa menu', post, slide, '/', len(media), meal)
                if meal == '중식':
                    selected = dict(item(' · '.join(foods), post, day), slide=slide)
                else:
                    dinner = (' · '.join(foods), slide)
        except (OSError, ValueError, requests.RequestException, subprocess.SubprocessError) as error:
            print('Casa photo', slide, type(error).__name__)
        if selected and dinner:
            break
    if selected and dinner:
        selected['dinner'], selected['dinner_slide'] = dinner
    return selected

def kakao(i,day):
    k=KEYS[i]
    for p in get('https://pf.kakao.com/rocket-web/web/profiles/'+k+'/posts').json()['items'][:4]:
        if p.get('status')!='published' or p.get('is_private') or p.get('unlisted'):continue
        age=(TODAY-dt.datetime.fromtimestamp(p['published_at']/1000,KST).date()).days
        media=p.get('media',[])
        if age not in (0,1) or not media:continue
        caption=' '.join(str(c.get('v','')) for c in p.get('contents',[]) if c.get('t')=='text')
        post='https://pf.kakao.com/'+k+'/'+str(int(p['id']))
        if i == 3:
            if re.search(r'\d{1,2}\s*월\s*\d{1,2}\s*일', caption) and not dated(caption, day):
                continue
            row = casa_menu(media, post, day, caption)
            if row:
                return row
            continue
        if i==2:
            for photo in media:
                url=photo.get('url','')
                if not re.match(r'^https://[\w.-]+\.kakaocdn\.net/',url):continue
                try:
                    im=Image.open(io.BytesIO(get(url).content)).convert('RGB')
                    block=ocr(im,(0,0,1,1)).splitlines()
                except Exception as exc:
                    print('Kakao photo',type(exc).__name__)
                    continue
                header=next((n for n,line in enumerate(block[:4]) if dated(line,day)),None)
                if header is None:continue
                print('Kakao date',block[header])
                text='\n'.join(block[header+1:])
                text=re.split(r'재료\s*공급|바뀔\s*수|변경될\s*수',text)[0]
                break
            else:continue
        else:
            url=media[0]['url']
            if not re.match(r'^https://[\w.-]+\.kakaocdn\.net/',url):continue
            im=Image.open(io.BytesIO(get(url).content)).convert('RGB')
        if i==1:
            x=None
            for pos in [0,.5]:
                title=ocr(im,(pos+.01,.123,pos+.49,.208),1,7)
                print('Kakao',i,repr(title))
                if dated(title,day) and '점심' in title.replace(' ',''):x=pos;break
            if x is None:continue
            text=ocr(im,(x+.004,.225,x+.496,.79))
        print('Kakao meal',i,post)
        lines=[re.sub(r'\s','',line) for line in text.splitlines()]
        lines=[x.replace("배주김지","배추김치").replace("샐러드,과일음료","샐러드,과일,음료") for x in lines]
        corrections={"지즈돈까스":"치즈돈까스","진미재까리고주볶음":"진미채꽈리고추볶음","배주김치":"배추김치",
         "해초셀러드":"해초샐러드","공치통조림":"꽁치통조림","뤄지콩나물국":"김치콩나물국","럼지콩나물국":"김치콩나물국","돼지괄비찌":"돼지갈비찜",
         "정포묵재귀가루무짐":"청포묵채김가루무침","세발나물잠깨6무짐":"세발나물참깨무침",
         "알타리김지":"알타리김치","오징어조무침":"오징어초무침","통들께":"통들깨","젖갈류":"젓갈류","김지콩나물국":"김치콩나물국","돼지갈비찍":"돼지갈비찜",
         "과리매주리알":"꽈리메추리알","오징어조무짐":"오징어초무침","잔지국수":"잔치국수",
         "정포묵재김가루무짐":"청포묵채김가루무침","강타리그지":"알타리김치"}
        foods=[]
        for x in lines:
            x=x.strip(",:;|.ㅣ").replace(".",", ")
            if x.startswith('(') and ')' not in x:x=x[1:]
            for wrong,right in corrections.items():x=x.replace(wrong,right)
            if i==1:x=yoon_line(x)
            if 2<=len(x)<40 and re.fullmatch(r'[가-힣0-9&/(),+ ]+',x) and re.search('[가-힣]{2}',x):
                foods.append(x)
        if len(foods)>=4:
            menu = ' · '.join(foods)
            if i == 1:
                menu = menu.replace('&',' & ').replace(',', ' · ')
            return item(menu, post, day)

def collect(i,day):
    try:return kakao(i,day) if i else donto(day)
    except Exception as e:print('ERROR',i,type(e).__name__)
if __name__=='__main__':
    with concurrent.futures.ThreadPoolExecutor(4) as pool:
        rows=list(pool.map(collect,range(4),[TODAY]*4))
        tomorrow=TODAY+dt.timedelta(days=1)
        ahead=list(pool.map(collect,range(4),[tomorrow]*4))
    Path('tomorrow.json').write_text(json.dumps(ahead,ensure_ascii=False),encoding='utf8')
    print('Tomorrow',tomorrow,[bool(x) for x in ahead])
    print('RESULT',[bool(x) for x in rows])
    with open('menus.json','w') as file:json.dump(rows,file,ensure_ascii=False)
