"""Fetch publicly listed menus only. Never use a personal login or cookies."""
import datetime as dt
import hashlib, os
import io, re, subprocess, concurrent.futures, requests, json, time
from pathlib import Path
from functools import lru_cache
from contextvars import ContextVar
from PIL import Image,ImageOps
import casa_table
from zoneinfo import ZoneInfo
KST=ZoneInfo('Asia/Seoul')
TODAY=dt.datetime.now(KST).date()
KEYS=['donto','_aKxdLs','_gdqxdn','_Bxebxon']
# Use one fresh profile URL per run so both dates use the same Instagram snapshot.
INSTAGRAM_PROFILE=f'https://www.instagram.com/donto_gasan/embed/?_={time.time_ns()}'
@lru_cache(maxsize=32)
def get(url):
    deadline = os.getenv('RETRY_BEFORE')
    for attempt in range(2):
        record = _report.get()
        if record is not None:
            record['requests'] += 1
        try:
            headers={'Cache-Control':'no-cache'} if url==INSTAGRAM_PROFILE else None
            r=requests.get(url,timeout=12,headers=headers)
            r.raise_for_status()
            return r
        except (requests.ConnectionError,requests.Timeout):
            if attempt or (deadline and dt.datetime.now(KST)+dt.timedelta(seconds=14)
                           >= dt.datetime.fromisoformat(deadline)):
                raise
            time.sleep(2)

# One diagnostic record per restaurant and target day, kept out of Hosting.
_report = ContextVar('report', default=None)

def issue(reason, meal='both', slide=None):
    record = _report.get()
    if record is not None:
        record['errors'].append(dict(reason=reason, meal=meal, slide=slide))

def closures(text):
    result = set()
    for line in text.splitlines():
        m = re.fullmatch(r'(점심|중식|저녁|석식)?(?:은|는)?[:：]?(휴무|미운영|없음|미제공|취소|운영하지않습니다)[.!]?', re.sub(r'\s+', '', line))
        if m and m[1]:
            result.add('menu' if m[1] in ('점심','중식') else 'dinner')
        elif m and m[2] == '휴무':
            result.update(('menu','dinner'))
    return sorted(result)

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
    if profile.get('username')!='donto_gasan':raise ValueError('unexpected profile')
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

def donto_columns(im,day,post,slide,compact=False):
    # A two-day board uses separate dated columns and horizontal meal labels.
    if compact:
        step,area,label_x,body_x=.456,(.15,.222,.44,.276),(.095,.177),(.088,.484)
        meals=[('menu','중식',.302,.329,.344,.645),('dinner','석식',.654,.68,.695,.855)]
    else:
        step,area,label_x,body_x=.445,(.12,.10,.48,.158),(.11,.245),(.09,.486)
        meals=[('menu','중식',.264,.304,.32,.674),('dinner','석식',.746,.78,.80,1)]
    left,top,right,bottom=area
    matches=[]
    dated_columns=False
    for offset in (0,step):
        header=re.sub(r'\s+','',ocr(im,(offset+left,top,offset+right,bottom),2,7))
        label=re.findall(r'(?<!\d)(\d{1,2})\.(\d{1,2})\(([월화수목금토일])요일\)',header)
        if len(label)>1:
            return None
        if label:
            dated_columns=True
        if (len(label)==1 and tuple(map(int,label[0][:2]))==(day.month,day.day)
                and label[0][2]=='월화수목금토일'[day.weekday()]):
            matches.append(offset)
    if not dated_columns and not compact:
        return donto_columns(im,day,post,slide,compact=True)
    if len(matches)!=1:
        return None
    x=matches[0]
    row=dict(item('',post,day),slide=slide)
    for field,marker,top,bottom,start,end in meals:
        heading=ocr(im,(x+label_x[0],top,x+label_x[1],bottom),2,7)
        if marker not in re.sub(r'\s+','',heading):
            continue
        body=ocr(im,(x+body_x[0],start,x+body_x[1],end),2)
        if field in closures(body):
            row.setdefault('closed',[]).append(field)
            continue
        value=meal_lines(marker+'\n'+body,field=='dinner')
        if value:
            row[field]=value
    if row['menu'] or row.get('dinner') or row.get('closed'):
        return row
    issue('unreadable',slide=slide)

def carousel(posts,day=None):
    day=day or TODAY
    # Pinned posts may precede the newest post. Choose before checking any photos.
    post=max(posts,key=lambda p:int(p['taken_at_timestamp']),default=None)
    if not post:return None
    if not re.fullmatch(r'[A-Za-z0-9_-]+',post['shortcode']):raise ValueError('invalid shortcode')
    print('Donto latest',post['shortcode'])
    observe_post('https://www.instagram.com/donto_gasan/p/'+post['shortcode']+'/', int(post['taken_at_timestamp']))
    edges=post.get('edge_sidecar_to_children',{}).get('edges') or [{'node':post}]
    titles=[]
    for slide,edge in enumerate(edges[:20],1):
        node=edge['node']
        url=node.get('display_url','')
        if node.get('is_video') or not re.match(r'^https://[\w.-]+\.(?:cdninstagram\.com|fbcdn\.net)/',url):continue
        try:
            data=get(url).content
            im=Image.open(io.BytesIO(data)).convert('RGB')
            title=ocr(im,(0,.03,1,.097),1,7)
            titles.append(title)
            print('Donto title',post['shortcode'],slide,repr(title[:60]))
            link='https://www.instagram.com/donto_gasan/p/'+post['shortcode']+'/'
            if not re.search(r'월\s*\d{1,2}\s*일',title):
                paired=donto_columns(im,day,link,slide)
                if paired:
                    paired['image_sha256']=hashlib.sha256(data).hexdigest()
                    return paired
                continue
            if not dated(title,day):continue
            row=dict(item('',link,day),slide=slide)
            for field, rect in [('menu',(0,0,1,.69)), ('dinner',(0,.56,1,1))]:
                try:
                    text=ocr(im,rect)
                    closed=closures(text)
                    if field in closed:
                        row.setdefault('closed',[]).append(field)
                    value=meal_lines(text,field=='dinner')
                    if value:
                        row[field]=value
                    elif field not in closed and re.search('석식|DINNER' if field=='dinner' else '중식|LUNCH', text,re.I):
                        issue('unreadable',field,slide)
                except (subprocess.SubprocessError,OSError) as exc:
                    issue(type(exc).__name__,field,slide)
            if row['menu'] or row.get('dinner') or row.get('closed'):
                return row
            issue('unreadable',slide=slide)
        except (OSError,ValueError,requests.RequestException,subprocess.SubprocessError) as exc:
            issue(type(exc).__name__,slide=slide)
    if titles and not any(titles):issue('empty OCR')

def donto(day):
    return carousel(instagram_posts(),day)

def ocr(im,rect,scale=1,mode=6):
    record = _report.get()
    if record is not None:
        record['ocr'] += 1
    im=im.crop(tuple(round(c*im.size[i%2]) for i,c in enumerate(rect)))
    im=ImageOps.autocontrast(im.convert('L'))
    if scale!=1:im=im.resize((int(im.width*scale),int(im.height*scale)),Image.Resampling.LANCZOS)
    buf=io.BytesIO()
    im.save(buf,format='PNG')
    return subprocess.check_output(['tesseract','stdin','stdout','-l','kor','--psm',str(mode)],input=buf.getvalue(),timeout=50).decode().strip()

def yoon_line(line):
    line=line.replace('지코바지킨','지코바치킨').replace('감자재볶음','감자채볶음')
    line=line.replace('소고기쏼국수','소고기쌀국수').replace('잡재말의억묵볶음','잡채말이어묵볶음')
    line=line.replace('비빔야재소면','비빔야채소면')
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
            food = {'짝두기': '깍두기', '메츄리알곤약조림': '메추리알곤약조림', '으도': '우동'}.get(food, food)
            if not re.fullmatch(r'[가-힣0-9&/(),+ ]+', food):
                continue
        elif restaurant == 1:
            food = yoon_line(food).replace(',', ' · ')
            food = {'목살김지찜': '목살김치찜', '한씩잡채': '한식잡채',
                    '게절나물': '계절나물', '교존지퀸': '교촌치킨'}.get(food, food)
        elif restaurant == 2:
            food = re.sub(r'(?<=/)세우[짓젓]$', '새우젓', food)
            food = {'양념잎지': '양념깻잎지', '케잡': '케찹',
                    '썩어된장찌게(감자, 두부)': '섞어된장찌개(감자, 두부)'}.get(food, food)
        foods.append(food)
    return ' · '.join(foods)

def observe_post(post, timestamp):
    report = _report.get()
    if report is not None:
        report.setdefault('posts', {})[post] = dt.datetime.fromtimestamp(timestamp, KST).isoformat()


def evidence(stage, meal='both', slide=None):
    report = _report.get()
    if report is not None:
        report['events'].append(dict(stage=stage, meal=meal, slide=slide))

def missing_state(post, failed, table):
    if table:
        return 'unreadable'
    if failed:
        return 'connection'
    return 'posted' if post else 'missing'

def meal_state(report, row, field):
    if row and field in row.get('closed', []):
        return 'closed'
    if row and row.get(field):
        if any(e['stage']=='reviewed' and e['meal']==field for e in report['events']):
            return 'reviewed'
        return 'found'
    stages = {e['stage'] for e in report['events'] if e['meal'] in (field, 'both')}
    return missing_state('post' in stages, 'connection' in stages, 'dated' in stages)

def casa_panel(im, meal, day):
    dinner = meal == 'dinner'
    table = casa_table.locate(im, dinner)
    if table:
        evidence('table',meal)
    wide = isinstance(im, Image.Image) and 1.45 < im.width / im.height < 1.75
    if wide:
        left,right = (.373,.547) if dinner else (.095,.273)
        label_y, header_y, body_y = (.300,.381), (.446,.466), (.469,.798)
    else:
        left,right = (.395,.562) if dinner else (.143,.313)
        label_y, header_y, body_y = (.396,.458), (.503,.534), (.533,.798)
    label = ocr(im,(left+.025,label_y[0],right-.022,label_y[1]),3,7)
    fixed = (left+.022,header_y[0],right-.025,header_y[1])
    title = '석식|저녁' if dinner else '중식|죠식|점심'
    opposite = '중식|죠식|점심' if dinner else '석식|저녁'
    attempts = [(table[0],3),(table[0],5),(fixed,5)] if table else [(fixed,5)]
    for rect,scale in attempts:
        header = re.sub(r'\s+', '', ocr(im,rect,scale,7))
        names = re.sub(r'\s+', '', label) + header
        if re.search(opposite, names):
            return None
        if not re.search(title, names):
            continue
        if not re.search(r'\d{1,2}[월./-]\d{1,2}',header):
            continue
        if not casa_table.date_matches(header,day):
            return None
        return table or (fixed,(left,body_y[0],right,body_y[1]),None)
    return None


def casa_menu(media, post, day, caption='', review=None):
    conflict = (not casa_table.date_matches(caption, day, optional=True)
                and not casa_table.caption_has_wrong_weekday(caption, day))
    result = item('',post,day)
    if not review or review.get('post') != post or review.get('date',day.isoformat()) != day.isoformat():
        review = {}
    # A consistent conflicting caption requires a byte-identical reviewed photo.
    if conflict and not review:
        return None
    report = _report.get()
    photos = {}
    if report is not None:
        report.setdefault('albums', {})[post] = photos
    closed = set()
    for slide,photo in reversed(list(enumerate(media,1))):
        if conflict and slide not in (review.get('slide'),review.get('dinner_slide')):
            continue
        url = photo.get('url','')
        if photo.get('type') != 'image' or not re.fullmatch(r'https://[\w.-]+\.kakaocdn\.net/.+',url):
            continue
        photos[str(slide)] = None
        try:
            data = get(url).content
            digest = hashlib.sha256(data).hexdigest()
            photos[str(slide)] = digest
            im = Image.open(io.BytesIO(data)).convert('RGB')
            evidence('downloaded',slide=slide)
        except (OSError,ValueError,requests.RequestException) as error:
            if isinstance(error,requests.RequestException):
                evidence('connection',slide=slide)
            issue(type(error).__name__,slide=slide)
            continue
        for field in ('dinner','menu'):
            if field in closed or result.get(field):
                continue
            slide_key = 'slide' if field == 'menu' else 'dinner_slide'
            if (review.get(field) and review.get(slide_key) == slide
                    and review.get(field+'_sha256') == digest):
                evidence('reviewed',field,slide)
                result[field],result[slide_key] = review[field],slide
                result[field+'_sha256'] = digest
                continue
            if conflict:
                continue
            try:
                panel = casa_panel(im,field,day)
                if not panel:
                    continue
                evidence('dated',field,slide)
                _,body,rows = panel
                text = ocr(im,body,4,6)
                if field in closures(text) or re.fullmatch(r'휴무|미제공|미운영',text.strip()):
                    closed.add(field)
                    continue
                if rows is not None:
                    foods = casa_table.read_rows(im,rows,ocr)
                    evidence('rows '+str(len(rows)),field,slide)
                else:
                    foods = [casa_table.food(line) for line in text.splitlines() if line.strip()]
                if not 4 <= len(foods) <= 20 or not all(foods):
                    issue('unreadable',field,slide)
                    continue
                result[field+'_sha256'] = digest
                result[field] = ' · '.join(foods)
                result[slide_key] = slide
                evidence('read',field,slide)
            except (OSError,ValueError,subprocess.SubprocessError) as error:
                issue(type(error).__name__,field,slide)
        if all(result.get(m) or m in closed for m in ('menu','dinner')):
            break
    if closed:
        result['closed'] = sorted(closed)
    return result if closed or result['menu'] or result.get('dinner') else None

YOON = '_aKxdLs'
YOON_DATE = re.compile(r'(?<!\d)(?:(20\d\d)[년./-])?(\d{1,2})[월./-](\d{1,2})(?!\d)일?(?:\(([월화수목금토일])\)?)?')

def yoon_date(text, day):
    matches = YOON_DATE.findall(re.sub(r'\s+', '', text))
    if len(matches) != 1:
        return False
    year, month, number, weekday = matches[0]
    return ((not year or int(year) == day.year) and int(month) == day.month
            and int(number) == day.day and (not weekday or weekday == '월화수목금토일'[day.weekday()]))

def yoon_column(headers, day):
    hits = [i for i, text in enumerate(headers) if yoon_date(text, day)
            and '점심' in re.sub(r'\s+', '', text) and not re.search('저녁|석식', text)]
    if len(hits) > 1:
        raise ValueError('conflicting lunch columns')
    return hits[0] if hits else None

@lru_cache(maxsize=12)
def yoon_headers(url):
    data = get(url).content
    im = Image.open(io.BytesIO(data)).convert('RGB')
    if not im.height <= im.width <= 1.6*im.height:
        return ()
    return tuple(ocr(im,(pos+.01,.123,pos+.49,.208),1.25,7) for pos in (0,.5))

def yoon_menu(posts, day):
    public = sorted((p for p in posts if p.get('status')=='published'
                     and not p.get('is_private') and not p.get('unlisted')),
                    key=lambda p:p['published_at'], reverse=True)
    photos = 0
    scanned = 0
    for n,p in enumerate(public[:8],1):
        age = (TODAY-dt.datetime.fromtimestamp(p['published_at']/1000,KST).date()).days
        if age < 0:
            continue
        if age > 7:
            print('Yoon outside 7 days',day,n)
            break
        scanned += 1
        post = 'https://pf.kakao.com/'+YOON+'/'+str(int(p['id']))
        observe_post(post, p['published_at']/1000)
        caption = '\n'.join(str(c.get('v','')) for c in p.get('contents',[]) if c.get('t')=='text')
        if yoon_date(caption,day):
            closed = closures(YOON_DATE.sub('',re.sub(r'[ \t]', '', caption)))
            if 'menu' in closed:
                return dict(item('',post,day),closed=closed)
        candidate = None
        for slide,photo in enumerate(p.get('media') or [],1):
            url = photo.get('url','')
            if photo.get('type')!='image' or not re.fullmatch(r'https://[\w.-]+\.kakaocdn\.net/.+',url):
                continue
            if photos >= 12:
                print('Yoon image limit',day,n,photos)
                return candidate
            photos += 1
            try:
                headers = yoon_headers(url)
            except (OSError, ValueError, requests.RequestException, subprocess.SubprocessError) as error:
                issue(type(error).__name__,'menu',slide)
                continue
            try:
                col = yoon_column(headers,day)
            except ValueError:
                issue('conflicting lunch columns','menu',slide)
                return None
            if col is None:
                continue
            evidence('dated', 'menu', slide)
            if _report.get() is not None:
                _report.get().setdefault('dated_post', post)
            print('Yoon matched',day,n,post,slide,col,photos)
            data = get(url).content
            digest = hashlib.sha256(data).hexdigest()
            if candidate:
                if candidate['image_sha256'] == digest:
                    continue
                issue('conflicting lunch photos','menu',slide)
                return None
            pos = col/2
            im = Image.open(io.BytesIO(data)).convert('RGB')
            for scale in (1,1.25):
                try:
                    text = ocr(im,(pos+.004,.225,pos+.496,.79),scale)
                except (OSError,subprocess.SubprocessError) as error:
                    issue(type(error).__name__,'menu',slide)
                    continue
                if 'menu' in closures(text):
                    return dict(item('',post,day),closed=['menu'])
                foods = []
                for line in text.splitlines():
                    line = re.sub(r'\s','',line).strip(',:;|.ㅣ')
                    line = yoon_line(line.replace('배주김지','배추김치').replace('배추김지','배추김치')
                                     .replace('샐러드,과일음료','샐러드,과일,음료').replace('잔지국수','잔치국수'))
                    if re.fullmatch(r'[가-힣0-9&/(),+]{2,39}',line) and re.search('[가-힣]{2}',line):
                        foods.append(line)
                if len(foods)>=4 and not re.search('석식|저녁|DINNER',text,re.I):
                    menu = ' · '.join(foods).replace('&',' & ').replace(',', ' · ')
                    candidate = dict(item(menu,post,day),slide=slide,column=('left','right')[col],image_sha256=digest)
                    break
            if not candidate:
                issue('unreadable','menu',slide)
                return None
        if candidate:
            return candidate
    print('Yoon no matching lunch',day,scanned,photos,'post limit' if len(public)>8 and scanned==8 else '')
    return None

def kakao(i,day,review=None):
    k=KEYS[i]
    posts=get('https://pf.kakao.com/rocket-web/web/profiles/'+k+'/posts').json()['items']
    if k==YOON:
        return yoon_menu(posts,day)
    for p in posts[:4]:
        if p.get('status')!='published' or p.get('is_private') or p.get('unlisted'):continue
        age=(TODAY-dt.datetime.fromtimestamp(p['published_at']/1000,KST).date()).days
        media=p.get('media',[])
        if age not in (0,1):continue
        caption=' '.join(str(c.get('v','')) for c in p.get('contents',[]) if c.get('t')=='text')
        post='https://pf.kakao.com/'+k+'/'+str(int(p['id']))
        observe_post(post, p['published_at']/1000)
        # Only accept an unambiguous single-day notice from this channel.
        dates=re.findall(r'\d{1,2}\s*[월/.]\s*\d{1,2}',caption)
        notice=re.sub(r'(?:\d{4}년\s*)?\d{1,2}\s*[월/.]\s*\d{1,2}일?', '', caption)
        closed=closures(notice) if len(dates)==1 and dated(caption,day) else []
        if closed and (not media or len(closed)==2):
            return dict(item('',post,day),closed=closed)
        if (len(dates)==1 and casa_table.date_matches(caption,day)
                and re.search('메뉴|식단|중식|점심|석식|저녁',caption)):
            evidence('post')
            if _report.get() is not None:
                _report.get().setdefault('dated_post',post)
        if not media:continue
        if i == 3:
            row = casa_menu(media, post, day, caption, review)
            if closed and row:
                for field in closed:
                    row.pop(field,None)
                    row.pop(field+'_sha256',None)
                    row.pop('slide' if field=='menu' else 'dinner_slide',None)
                row.setdefault('menu','')
            if row or closed:
                row=row or item("",post,day)
                if closed:row['closed']=sorted(set(row.get('closed',[])).union(closed))
                return row
            continue
        if i==2:
            readable=False
            for slide, photo in enumerate(media, 1):
                url=photo.get('url','')
                if not re.match(r'^https://[\w.-]+\.kakaocdn\.net/',url):continue
                try:
                    im=Image.open(io.BytesIO(get(url).content)).convert('RGB')
                    block=ocr(im,(0,0,1,1)).splitlines()
                except Exception as exc:
                    issue(type(exc).__name__)
                    continue
                readable=readable or bool(block)
                header=next((n for n,line in enumerate(block[:4]) if dated(line,day)),None)
                if header is None:continue
                evidence('dated', 'menu', slide)
                if _report.get() is not None:
                    _report.get().setdefault('dated_post', post)
                print('Kakao date',block[header])
                text='\n'.join(block[header+1:])
                text=re.split(r'재료\s*공급|바뀔\s*수|변경될\s*수',text)[0]
                break
            else:
                if not readable:issue('empty OCR')
                continue
        if re.search(r'석식|저녁|DINNER',text,re.I) or (i==2 and re.search('석식|저녁',block[header])):
            issue('unverified meal layout')
            continue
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
            if 2<=len(x)<40 and re.fullmatch(r'[가-힣0-9&/(),+ ]+',x) and re.search('[가-힣]{2}',x):
                foods.append(x)
        if len(foods)>=4:
            menu = ' · '.join(foods)
            row=dict(item(menu,post,day), slide=slide)
            if closed:row['closed']=closed
            return row
        issue('unreadable','menu')

def collect(i,day,review=None):
    report=dict(key=KEYS[i],date=day.isoformat(),errors=[],events=[],requests=0,ocr=0)
    started=time.monotonic()
    token=_report.set(report)
    try:
        row=kakao(i,day,review) if i else donto(day)
    except Exception as exc:
        if isinstance(exc, (requests.RequestException, TimeoutError)):
            evidence('connection')
        issue(type(exc).__name__)
        row=None
    finally:
        _report.reset(token)
    report['seconds']=round(time.monotonic()-started,2)
    report['meals']=[field for field in ('menu','dinner') if row and row.get(field)]
    report['state']='found' if row else 'error' if report['errors'] else 'missing'
    if any(e['reason'] in ('ConnectTimeout','ReadTimeout','ConnectionError','HTTPError','TimeoutError')
           for e in report['errors']):
        report['events'].append(dict(stage='connection',meal='both',slide=None))
    report['status']={field:meal_state(report,row,field) for field in ('menu','dinner')}
    if row:
        report['selection'] = {field: row[field] for field in
                               ('post', 'slide', 'dinner_slide', 'column') if field in row}
    print('Collection', {k:v for k,v in report.items() if k not in ('events','albums')})
    return row,report

if __name__=='__main__':
    if os.environ.get('COLLECTION_DAY',str(TODAY)) != str(TODAY):
        raise ValueError('Expired collection day')
    verified=json.loads(Path('verified.json').read_text(encoding='utf8'))
    reports=[]
    with concurrent.futures.ThreadPoolExecutor(len(KEYS)) as pool:
        for filename,day in [('menus',TODAY),('tomorrow',TODAY+dt.timedelta(days=1))]:
            reviews=verified.get(day.isoformat(),{})
            rows,details=zip(*pool.map(collect,range(len(KEYS)),[day]*len(KEYS),
                                        [reviews.get(key) for key in KEYS]))
            reports.extend(details)
            Path(filename+'.json').write_text(json.dumps(rows,ensure_ascii=False),encoding='utf8')
    Path('collection.json').write_text(json.dumps(reports),encoding='utf8')
    if os.getenv('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'],'a',encoding='utf8') as summary:
            print('\n|Date|Restaurant|Lunch|Dinner|Errors|HTTP|OCR|Seconds|',file=summary)
            print('|---|---|---|---|---|---|---|---|',file=summary)
            for r in reports:
                errors = ', '.join(sorted({e['reason'] for e in r['errors']}))
                print(f"|{r['date']}|{r['key']}|{r['status']['menu']}|{r['status']['dinner']}|"
                      f"{errors}|{r['requests']}|{r['ocr']}|{r['seconds']}|",file=summary)
            failures = sum(bool(r['errors']) for r in reports)
            print('\nCollection errors:', failures, 'of', len(reports),file=summary)
