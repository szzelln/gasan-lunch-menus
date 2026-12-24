import datetime as dt
import io
import json
import unittest
from unittest.mock import patch

import collect
import prepare
from collect import KEYS


class Publication(unittest.TestCase):
    def setUp(self):
        self.day = '2026-12-20'
        self.next = '2026-12-21'
        self.meal = dict(date=self.day, post='https://www.instagram.com/donto_gasan/p/sample/',
                         slide=2, menu='', dinner='굴국밥 · 석박지')
        self.empty = [None]*len(KEYS)

    def build(self, current=None, ahead=None, cached=None, errors=(), reason='Timeout'):
        rows = [current]+self.empty[1:]
        tomorrow = [ahead]+self.empty[1:]
        reports = []
        for date, items in [(self.day,rows),(self.next,tomorrow)]:
            for key, row in zip(KEYS,items):
                issues = [dict(reason=reason)] if key in errors else []
                reports.append(dict(key=key,date=date,errors=issues,
                                    state='found' if row else 'error' if issues else 'missing'))
        return prepare.build(self.day,rows,tomorrow,{},cached or dict(date=self.day),reports)

    def test_saturday_and_holiday(self):
        for day in ('2026-12-19','2026-12-25'):
            self.day = day
            self.next = (dt.date.fromisoformat(day)+dt.timedelta(days=1)).isoformat()
            self.assertEqual(self.build(),(None,'empty'))

    def test_sunday_tomorrow_only_then_rollover(self):
        monday = dict(self.meal,date=self.next)
        doc, why = self.build(ahead=monday)
        self.assertEqual(why,'updated')
        self.assertEqual(doc['list'],self.empty)
        self.assertEqual(doc['tomorrow'][0],monday)
        self.day,self.next = self.next,'2026-12-22'
        self.assertEqual(self.build(cached=doc)[0]['list'][0],monday)

    def test_partial_failure_and_repeat(self):
        doc,_ = self.build(self.meal,errors=KEYS[1:])
        self.assertEqual(doc['list'][0],self.meal)
        self.assertEqual(self.build(self.meal,cached=dict(doc,checked='10:00')),(None,'unchanged'))
        self.assertEqual(self.build(errors=KEYS[1:2]),(None,'empty'))

    def test_total_failure_even_with_cache(self):
        doc,_ = self.build(self.meal)
        with self.assertRaises(ValueError):
            self.build(cached=doc,errors=KEYS)
        with self.assertRaises(ValueError):
            self.build(errors=KEYS[:1],reason='unreadable')

    def test_lunch_then_dinner_and_cancellation(self):
        lunch = dict(self.meal,menu='갈비탕')
        del lunch['dinner']
        doc,_ = self.build(lunch)
        both,_ = self.build(self.meal,cached=doc)
        self.assertEqual(both['list'][0],dict(self.meal,menu='갈비탕'))
        self.assertEqual(self.build(lunch,cached=both),(None,'unchanged'))
        updated,_ = self.build(dict(lunch,closed=['dinner']),cached=both)
        self.assertEqual(updated['list'][0],dict(lunch,closed=['dinner']))
        notice = dict(self.meal,post='https://www.instagram.com/donto_gasan/p/new/',closed=['dinner'],dinner='')
        self.assertEqual(self.build(notice,cached=both)[0],updated)
        dinner,_ = self.build(self.meal)
        removed,_ = self.build(notice,cached=dinner)
        self.assertNotIn('dinner',removed['list'][0])
        self.assertEqual(self.build(cached=removed),(None,'unchanged'))
        self.assertEqual(collect.closures('석식 없음'),['dinner'])

    def test_dinner_photo_identity(self):
        key = '_Bxebxon'
        old = dict(self.meal,post='https://pf.kakao.com/_Bxebxon/7',dinner_slide=3,menu='밥')
        new = dict(old,dinner_slide=4,dinner='수제비')
        self.assertEqual(prepare.merge(key,self.day,new,old,old),new)
        self.assertIsNone(prepare.merge(key,self.day,dict(new,menu=' ',dinner='x'*900),None,{}))

    def test_same_album_partial_refresh(self):
        key = '_Bxebxon'
        old = dict(self.meal,post='https://pf.kakao.com/_Bxebxon/7',dinner_slide=2,menu='밥')
        lunch = {k:v for k,v in old.items() if not k.startswith('dinner')}
        self.assertEqual(prepare.merge(key,self.day,lunch,old,{}),old)
        replaced = dict(lunch,slide=4)
        self.assertEqual(prepare.merge(key,self.day,replaced,old,{}),replaced)

    def test_casa_hashes_are_per_meal(self):
        key = '_Bxebxon'
        post = 'https://pf.kakao.com/_Bxebxon/7'
        a,b,c = 'a'*64,'b'*64,'c'*64
        old = dict(date=self.day,post=post,menu='밥 · 국 · 김치',dinner='국수',
                   slide=2,dinner_slide=3,menu_sha256=a,dinner_sha256=b)
        review = dict(old,menu='검수밥',dinner='검수국수')
        def merge(fresh, first, last, checked=review):
            return prepare.merge(key,self.day,fresh,old,checked,{post:{'2':first,'3':last}})
        self.assertEqual(merge(None,a,b),review)
        self.assertIsNone(merge(None,c,c))
        fresh = dict(old,menu='새밥',menu_sha256=c)
        self.assertEqual(merge(fresh,c,b),dict(fresh,dinner='검수국수'))
        self.assertEqual(merge(dict(old,menu='밥'),a,b,{})['menu'],'밥')
        self.assertNotIn('dinner',merge(None,a,c))
        self.assertEqual(merge(None,None,None,{}),old)
        self.assertIsNone(prepare.merge(key,self.day,None,None,review))
        legacy = {k:v for k,v in old.items() if not k.endswith('sha256')}
        self.assertEqual(prepare.merge(key,self.day,None,legacy,review),legacy)
        self.assertIsNone(prepare.merge(key,self.day,None,legacy,{}, {post:{'2':c}}))
        with self.assertRaises(ValueError):
            merge(dict(old,menu_sha256='bad'),a,b)
        cancelled = dict(date=self.day,post=post,closed=['menu'])
        self.assertNotIn('검수밥',str(merge(cancelled,a,b)))

    def test_review_when_only_the_board_is_identified(self):
        key = '_Bxebxon'
        post = 'https://pf.kakao.com/_Bxebxon/7'
        review = dict(post=post,slide=2,menu='검수밥',menu_sha256='a'*64)
        reports = [dict(date=day,key=k,state='missing',errors=[])
                   for day in (self.day,self.next) for k in KEYS]
        casa = next(r for r in reports if r['key']==key)
        casa.update(albums={post:{'2':'a'*64}},state='error',errors=[dict(reason='unreadable')])
        doc,_ = prepare.build(self.day,self.empty,self.empty,{self.day:{key:review}},
                              dict(date=self.day),reports)
        self.assertEqual(doc['list'][KEYS.index(key)],dict(review,date=self.day))

    def test_no_stale_report_or_bad_review(self):
        with self.assertRaises(ValueError):
            prepare.build(self.day,self.empty,self.empty,{},{},[])
        with self.assertRaises(ValueError):
            prepare.merge('donto',self.day,self.meal,None,dict(self.meal,dinner=123))

    def test_donto_review_follows_photo_content(self):
        review=dict(self.meal,slide=1,image_sha256='a'*64,menu='검수 식단')
        fresh=dict(review,menu='새 식단')
        self.assertEqual(prepare.merge('donto',self.day,fresh,None,review),review)
        fresh['image_sha256']='b'*64
        self.assertEqual(prepare.merge('donto',self.day,fresh,review,review),fresh)

    def test_dinner_only_images(self):
        day = dt.date.fromisoformat(self.day)
        with patch.object(collect,'get') as fetch, patch.object(collect.Image,'open'), patch.object(collect,'ocr') as ocr:
            fetch.return_value.content = b'photo'
            ocr.side_effect = ['12월20일','','석식\n굴국밥\n석박지']
            post = dict(shortcode='sample',taken_at_timestamp=1,display_url='https://a.cdninstagram.com/a')
            self.assertEqual(collect.carousel([post],day),dict(self.meal,slide=1))
            ocr.side_effect = ['석식','12월20일','국밥\n김치\n김구이\n만두','중식','12월19일']
            row = collect.casa_menu([dict(type='image',url='https://a.kakaocdn.net/a')],'post',day)
            self.assertEqual((row['menu'],row['dinner_slide']),('',1))
            self.assertIn('국밥',row['dinner'])

    def test_missing_distinct_from_error(self):
        with patch.object(collect,'donto',side_effect=[None,TimeoutError()]):
            self.assertEqual(collect.collect(0,collect.TODAY)[1]['state'],'missing')
            self.assertEqual(collect.collect(0,collect.TODAY)[1]['state'],'error')

    def test_preserve_keeps_bytes_and_allows_deploy(self):
        raw = json.dumps(dict(date=collect.TODAY.isoformat(),list=[dict(self.meal,date=collect.TODAY.isoformat())]+self.empty[1:])).encode()
        response = io.BytesIO(raw)
        response.geturl = lambda: prepare.feed
        with patch('prepare.urlopen',return_value=response), patch('prepare.version_download'), \
             patch('prepare.Path.write_bytes') as save, patch('prepare.decide') as decide:
            prepare.main(True)
        save.assert_called_once_with(raw)
        decide.assert_called_once_with('preserved')

    def test_preserve_requires_today(self):
        response = io.BytesIO(json.dumps(dict(date=self.day,list=self.empty)).encode())
        response.geturl = lambda: prepare.feed
        with patch('prepare.urlopen',return_value=response), self.assertRaises(ValueError):
            prepare.main(True)

class Schedule(unittest.TestCase):
    def test_backup_slot_expiry_and_duplicate(self):
        from ops import dispatch_menu
        from ops.collection_window import permit
        day = dt.datetime(2026,12,22,7,30,tzinfo=collect.KST)
        for now in (day,day.replace(hour=8),day.replace(hour=16),day.replace(hour=17)):
            self.assertTrue(permit(now,'','workflow_dispatch',now.isoformat()))
            self.assertFalse(permit(now+dt.timedelta(days=1),'','workflow_dispatch',now.isoformat()))
        with patch.object(dispatch_menu,'request') as request:
            response = request.return_value.__enter__.return_value
            response.read.return_value = json.dumps({"workflow_runs": [
                dict(id=1, event="schedule", status="queued", created_at=day.isoformat())
            ]}).encode()
            self.assertEqual(dispatch_menu.run(day+dt.timedelta(minutes=5),'test'),'Collection pending for this interval')
            self.assertEqual(request.call_count,1)

    def test_retry_budget(self):
        with patch('collect.requests.get') as get, patch('collect.time.sleep'), patch.dict('os.environ',RETRY_BEFORE='2000-01-01T00:00:00+09:00'):
            get.side_effect = collect.requests.ConnectionError()
            with self.assertRaises(collect.requests.ConnectionError):
                collect.get('https://example.invalid/late')
            self.assertEqual(get.call_count,1)
        with patch('collect.requests.get') as get, patch('collect.time.sleep'):
            get.side_effect = collect.requests.HTTPError()
            with self.assertRaises(collect.requests.HTTPError):
                collect.get('https://example.invalid/bad')
            self.assertEqual(get.call_count,1)

    def test_kst_windows_and_delayed_runs(self):
        from ops.collection_window import allowed
        from pathlib import Path
        workflow = Path(__file__).with_name('.github').joinpath('workflows/menu.yml').read_text(encoding='utf8')
        self.assertIn("- cron: '30 7 * * *'",workflow)
        self.assertIn("if: steps.prepare.outputs.publish == 'true'",workflow)
        self.assertIn("if: needs.collect.outputs.publish == 'true'",workflow)
        early = "30 22 * * *"
        self.assertIn(f"- cron: '{early}'",workflow)
        for hour,minute,expected in [(7,29,False),(7,30,True),(8,30,True),(13,1,False)]:
            now = dt.datetime(2026,12,22,hour,minute,tzinfo=collect.KST)
            self.assertEqual(allowed(now.astimezone(dt.timezone.utc),early,"schedule"),expected)
        for kind,hour,minute,expected in [('morning',9,0,True),('morning',13,1,False),
                 ('morning',16,35,False),('evening',16,29,False),('evening',16,30,True),
                 ('evening',17,30,True),('evening',18,50,True),('evening',19,1,False),
                 ('manual',23,0,True)]:
            now = dt.datetime(2026,12,20,hour,minute,tzinfo=collect.KST)
            schedule = '30 7 * * *' if kind=='evening' else '0 0 * * *'
            event = 'workflow_dispatch' if kind=='manual' else 'schedule'
            self.assertEqual(allowed(now.astimezone(dt.timezone.utc),schedule,event),expected)

class ObservedMenus(unittest.TestCase):
    def test_verified_ocr_corrections(self):
        self.assertEqual(collect.correct_menu('초밥 · 으도', 0), '초밥 · 우동')
        self.assertEqual(collect.correct_menu('목살김지찜 · 한씩잡채 · 게절나물 · 교존지퀸', 1),
                         '목살김치찜 · 한식잡채 · 계절나물 · 교촌치킨')
        self.assertEqual(collect.correct_menu('케잡', 2), '케찹')

    def test_over_night_kakao_photo_uses_board_date(self):
        day = dt.date(2026, 12, 24)
        published = dt.datetime(2026, 12, 23, 23, 43, tzinfo=collect.KST)
        post = dict(id=115720134, status='published', published_at=int(published.timestamp()*1000),
                    media=[dict(type='image', url='https://a.kakaocdn.net/board')])
        photo = io.BytesIO()
        collect.Image.new('RGB', (10, 10)).save(photo, 'PNG')
        with patch.object(collect, 'TODAY', day), patch.object(collect, 'get') as get, patch.object(
                collect, 'ocr', return_value='12월 24일\n햇살순살돈까스\n쌀밥\n김치\n샐러드'):
            get.return_value.content = photo.getvalue()
            get.return_value.json.return_value = {'items': [post]}
            row, report = collect.collect(2, day)
            self.assertEqual((row['date'], row['slide']), ('2026-12-24', 1))
            self.assertIn('햇살순살돈까스', row['menu'])
            self.assertEqual(report['posts'][row['post']], published.isoformat())
            self.assertIsNone(collect.kakao(2, day + dt.timedelta(days=1)))
