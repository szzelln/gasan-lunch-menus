"""Only publish date-checked menu text and public restaurant links."""
import json, os, re, sys, datetime as dt
from pathlib import Path
from urllib.request import urlopen
from zoneinfo import ZoneInfo
from collect import correct_menu, KEYS, YOON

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

MEALS = ('menu', 'dinner')
CASA = '_Bxebxon'
feed = os.getenv('MENU_FEED_URL', 'https://lunch-menus-27257.web.app/today.json')

def valid_source(row, key, day):
    if not isinstance(row, dict) or row.get('date') != day:
        return False
    rule = (r'https://www\.instagram\.com/donto_gasan/p/[A-Za-z0-9_-]+/' if key == 'donto'
            else r'https://pf\.kakao\.com/' + re.escape(key) + r'/[0-9]+')
    return isinstance(row.get('post'), str) and bool(re.fullmatch(rule, row['post']))

def clean(value, key):
    if not isinstance(value, str) or not 0 < len(value.strip()) < 900:
        return ''
    text = correct_menu(value.strip(), KEYS.index(key)).strip()
    return text if len(text) < 900 else ''

def photo(row, key, meal):
    return row.get('dinner_slide' if meal == 'dinner' and key != 'donto' else 'slide')

def same_photo(row, base, key, meal, slide):
    if row.get('post') != base['post'] or photo(row,key,meal) != slide:
        return False
    if key == CASA:
        return row.get(meal+'_sha256') == base.get(meal+'_sha256')
    if key == 'donto' and row.get('image_sha256'):
        return row['image_sha256'] == base.get('image_sha256')
    return key != YOON or all(row.get(k)==base.get(k) for k in ('column','image_sha256'))

def casa_source(day, fresh, old, review, albums):
    """Bind unreadable cells to actual photos, never just an album position."""
    source = fresh or (review if review.get('post') in albums else old) or review
    if not source or 'post' not in source:
        return None
    observed = albums.get(source['post'])
    if observed is None:
        return fresh or old
    base = dict(fresh or {}, date=day, post=source['post'])
    for meal in MEALS:
        if base.get(meal) or meal in base.get('closed',[]):
            continue
        name = 'slide' if meal == 'menu' else 'dinner_slide'
        digest = meal+'_sha256'
        for candidate in (review,old):
            if not candidate or candidate.get('post') != source['post'] or not candidate.get(meal):
                continue
            index = candidate.get(name)
            if not index or str(index) not in observed:
                continue
            actual = observed[str(index)]
            if actual and actual == candidate.get(digest):
                base[name],base[digest] = index,actual
                break
            if actual is None and candidate is old:
                base[name],base[meal] = index,old[meal]
                if digest in old:
                    base[digest] = old[digest]
                break
    return base

def merge(key, day, fresh, old, checked, albums=None):
    if not valid_source(old, key, day):
        old = None
    if not valid_source(fresh, key, day):
        fresh = None
    if not isinstance(checked, dict):
        raise ValueError('Invalid review')
    review = {'date': day, **checked}
    if checked and (not valid_source(review,key,day) or any(
            field in checked and checked[field] != '' and not clean(checked[field],key)
            for field in MEALS)):
        raise ValueError('Invalid review for '+key)
    if key == CASA:
        base = casa_source(day,fresh,old,review,albums or {})
    else:
        base = fresh or old or (review if checked and key not in ('donto',YOON) else None)
    if not base:
        return None
    # A separate cancellation notice can withdraw dinner without changing
    # the lunch source. Keep that source and never copy food onto the notice.
    closed = set(base.get('closed', []))
    if closed and old and not any(base.get(field) for field in MEALS) and (
            key != CASA or base['post'] != old['post'] or not albums):
        base = old
        closed.update(old.get('closed', []))
    if old and old['post'] == base['post']:
        closed.update(field for field in old.get('closed', []) if not base.get(field))
    result = dict(date=day, post=base['post'], menu='')
    if key == 'donto' and base.get('image_sha256'):
        if not re.fullmatch('[0-9a-f]{64}',base['image_sha256']):
            raise ValueError('Invalid Donto image identity')
        result['image_sha256'] = base['image_sha256']
    if key == YOON and 'column' in base:
        if base['column'] not in ('left','right') or not re.fullmatch('[0-9a-f]{64}',base.get('image_sha256','')):
            raise ValueError('Invalid Yoon image identity')
        result.update(column=base['column'],image_sha256=base['image_sha256'])
    if closed:
        result['closed'] = sorted(closed)

    for meal in MEALS:
        slide = photo(base,key,meal)
        # A lost column can be recovered only if the other column confirms
        # the same photo that previously contained both meals.
        if key == CASA and not albums and slide is None and not base.get(meal) and old and old['post'] == base['post']:
            other = photo(base,key,'dinner' if meal == 'menu' else 'menu')
            if other == photo(old,key,meal) == photo(old,key,'dinner' if meal == 'menu' else 'menu'):
                slide = other
        if slide is not None and (type(slide) is not int or slide < 1):
            raise ValueError('Invalid photo')
        if meal in closed:
            if fresh and fresh.get(meal):
                print('::warning::Conflicting closure', key,day,meal)
            continue
        digest = base.get(meal+'_sha256')
        if key == CASA and digest is not None and (not slide or not isinstance(digest,str)
                                                   or not re.fullmatch('[0-9a-f]{64}',digest)):
            raise ValueError('Invalid Casa photo identity')
        value = clean(base.get(meal),key)
        if old and same_photo(old,base,key,meal,slide):
            previous = clean(old.get(meal),key)
            if previous and (not value or (key != CASA and len(previous.split(' · ')) > len(value.split(' · ')))):
                value = previous
        if meal in checked and (key != CASA or digest) and same_photo(checked,base,key,meal,slide):
            value = clean(checked[meal],key)
        if value:
            result[meal] = value
            if key == CASA and digest:
                result[meal+'_sha256'] = digest
            if slide is not None:
                result['dinner_slide' if meal == 'dinner' and key != 'donto' else 'slide'] = slide
    if result['menu'] or result.get('dinner') or (closed and old):
        return result
    return None

def slots(rows):
    if not isinstance(rows,list) or len(rows) != len(KEYS) or any(
            row is not None and not isinstance(row,dict) for row in rows):
        raise ValueError('Invalid feed slots')
    return rows

def build(today, rows, ahead, verified, cached, reports):
    tomorrow = (dt.date.fromisoformat(today)+dt.timedelta(days=1)).isoformat()
    targets = [(today,'list',slots(rows)),(tomorrow,'tomorrow',slots(ahead))]
    expected = [(key,day) for day,_,_ in targets for key in KEYS]
    if [(r['key'],r['date']) for r in reports] != expected:
        raise ValueError('Missing or stale collection report')
    errors = 0
    found = 0
    for report, row in zip(reports, rows+ahead):
        key, day = report['key'], report['date']
        if report['state'] != ('found' if row else 'error' if report['errors'] else 'missing'):
            raise ValueError('Inconsistent collection report')
        if report['errors']:
            errors += 1
            print('::warning::Collection' if __name__ == '__main__' else 'Collection warning',key,day,report['errors'])
        if valid_source(row,key,day) and (row.get('closed') or any(clean(row.get(m),key) for m in MEALS)):
            found += 1
        elif row:
            print('Rejected menu',key,day)
    if not found and any(rows+ahead):
        raise ValueError('All collected rows failed validation')
    confirmed_casa = False
    for report in reports:
        if report['key'] != CASA:
            continue
        review = verified.get(report['date'],{}).get(CASA,{})
        if not isinstance(review,dict):
            raise ValueError('Invalid Casa review')
        photos = report.get('albums',{}).get(review.get('post'),{})
        if any(review.get(m) and review.get(m+'_sha256') and
               photos.get(str(photo(review,CASA,m))) == review[m+'_sha256'] for m in MEALS):
            confirmed_casa = True
    if errors and not found and not confirmed_casa and (errors == len(expected) or any(
            e['reason'] in ('unreadable','empty OCR','unverified meal layout','CalledProcessError','TimeoutExpired','UnidentifiedImageError')
            for r in reports for e in r['errors'])):
        raise ValueError('No usable results after collection errors')
    yesterday = (dt.date.fromisoformat(today)-dt.timedelta(days=1)).isoformat()
    by_source = {(r['date'],r['key']):r for r in reports}
    doc = dict(date=today)
    status = {}
    for day, field, incoming in targets:
        prior = [None]*len(KEYS)
        if cached['date'] == today:
            prior = slots(cached.get(field, prior))
        elif cached['date'] == yesterday and day == today:
            prior = slots(cached.get('tomorrow',prior))
        doc[field] = []
        for key,new,old in zip(KEYS,incoming,prior):
            report = by_source[day,key]
            merged = merge(key,day,new,old,verified.get(day,{}).get(key,{}),report.get('albums'))
            doc[field].append(merged)
            if os.getenv('GITHUB_RUN_ID'):
                selection = {}
                for meal in MEALS:
                    if not merged or not merged.get(meal):
                        continue
                    slide = photo(merged, key, meal)
                    review = verified.get(day, {}).get(key, {})
                    reviewed = (meal in review and same_photo(review, merged, key, meal, slide)
                                and clean(review[meal], key) == merged[meal])
                    source = ('review' if reviewed else 'current' if new
                              and same_photo(new, merged, key, meal, slide)
                              and clean(new.get(meal), key) == merged[meal] else 'cache')
                    selection[meal] = dict(source=source, post=merged['post'], slide=slide,
                                           posted_at=report.get('posts', {}).get(merged['post']),
                                           observed=report.get('status', {}).get(meal))
                print('Publication evidence', json.dumps(dict(date=day, key=key, meals=selection)))
            if 'status' in report:
                states = dict(report['status'])
                for meal in MEALS:
                    if merged and merged.get(meal):
                        states[meal] = 'found'
                    elif merged and meal in merged.get('closed',[]):
                        states[meal] = 'closed'
                post = report.get('dated_post')
                if post and valid_source(dict(date=day,post=post),key,day):
                    states['post'] = post
                status.setdefault(day,{})[key] = states
    if status:
        doc['status'] = status
        if os.getenv('GITHUB_STEP_SUMMARY'):
            with open(os.environ['GITHUB_STEP_SUMMARY'],'a',encoding='utf8') as summary:
                print('\nAfter cache and review matching',file=summary)
                for day,shops in status.items():
                    for key,state in shops.items():
                        print(f"- {day} {key} · lunch {state['menu']} · dinner {state['dinner']}",file=summary)
    if not any(doc['list']+doc['tomorrow']):
        return None, 'empty'
    if all(cached.get(k) == v for k,v in doc.items()):
        return None, 'unchanged'
    return doc, 'updated'

def decide(reason):
    publish = reason in ('updated','preserved')
    print('Publication',reason)
    for name,line in [('GITHUB_OUTPUT','publish='+str(publish).lower()),
                      ('GITHUB_STEP_SUMMARY','Menu publication – '+reason)]:
        if os.getenv(name):
            with open(os.environ[name],'a',encoding='utf8') as output:
                print(line,file=output)

def main(preserve=False):
    now=dt.datetime.now(ZoneInfo('Asia/Seoul'))
    today=now.date().isoformat()
    with urlopen(feed,timeout=15) as response:
        if response.geturl() != feed:
            raise ValueError('Expected direct feed')
        raw=response.read()
    cached=json.loads(raw)
    dt.date.fromisoformat(cached['date'])
    slots(cached['list'])
    site=Path('site')
    if preserve:
        if cached['date'] != today or not any(row and any(row.get(m) for m in MEALS) for row in cached['list']):
            raise ValueError('No current feed to preserve')
        reason='preserved'
    else:
        def load(name):
            return json.loads(Path(name+'.json').read_text(encoding='utf8'))
        doc,reason=build(today,load('menus'),load('tomorrow'),load('verified'),cached,load('collection'))
        if doc is None:
            decide(reason)
            return
        doc['checked']=now.strftime('%H:%M')
        raw=json.dumps(doc,ensure_ascii=False).encode()
    (site/'today.json').write_bytes(raw)
    version_download(site)
    decide(reason)

if __name__ == '__main__':
    main(sys.argv[1:] == ['--preserve-feed'])
