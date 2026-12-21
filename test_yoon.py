import datetime as dt
import unittest
from unittest.mock import patch

import collect
import prepare
from collect import yoon_line

class YoonMenu(unittest.TestCase):
    def test_food_names(self):
        for raw, expected in [
            ('중화미빔밥', '중화비빔밥'), ('계란후락의','계란후라이'),
            ('등심당수육','등심탕수육'), ('전파래자반','건파래자반'),
            ('짜샤이무짐/김지','짜샤이무침,김치'), ('김지','김치'),
            ('국내산배추김지','국내산배추김치'), ('오이무짐','오이무침'),
            ('탕수육/소스','탕수육/소스'), ('김치찌개','김치찌개'),
        ]:
            self.assertEqual(yoon_line(raw), expected)
            self.assertEqual(yoon_line(expected), expected)


class YoonPublication(unittest.TestCase):
    monday = dt.date(2026,12,21)
    headers = ('12/18(금,점심)', '12/21(월,점심)')
    expected = '소고기쌀국수 · 지코바치킨 · 잡채말이어묵볶음 · 감자채볶음 · 계절나물 · 국내산배추김치 · 샐러드 · 과일 · 음료'

    def post(self,age=3,number=1):
        published = dt.datetime.combine(self.monday-dt.timedelta(days=age),dt.time(11),collect.KST)
        return dict(id=number,status='published',title='12월 17일 금요일 메뉴안내',
                    published_at=int(published.timestamp()*1000),
                    media=[dict(type='image',url='https://a.kakaocdn.net/'+str(number))])

    def read(self,posts,day=None,now=None,headers=None):
        with patch.object(collect,'TODAY',now or self.monday), \
             patch.object(collect,'yoon_headers',side_effect=headers or [self.headers]), \
             patch.object(collect,'get') as fetch, patch.object(collect.Image,'open'), \
             patch.object(collect,'ocr',return_value='소고기쌀국수\n지코바지킨\n잡채말이어묵볶음\n감자재볶음\n계절나물\n국내산배추김치\n샐러드,과일 음료'):
            fetch.return_value.content=b'photo'
            return collect.yoon_menu(posts,day or self.monday)

    def test_friday_to_monday(self):
        friday = self.monday-dt.timedelta(days=3)
        posts = [self.post()]
        self.assertEqual(self.read(posts,friday,friday)['column'],'left')
        for offset in (-2,-1,1):
            day = self.monday+dt.timedelta(days=offset)
            self.assertIsNone(self.read(posts,day,day))
        for offset in (-1,0):
            row = self.read(posts,now=self.monday+dt.timedelta(days=offset))
            self.assertEqual((row['column'],row['slide'],row['menu']),('right',1,self.expected))
            self.assertNotIn('dinner',row)
            self.assertEqual(collect.correct_menu(row['menu'],1),self.expected)

    def test_window_and_headers(self):
        self.assertIsNotNone(self.read([self.post(7)]))
        for age in (-1,8):
            self.assertIsNone(self.read([self.post(age)]))
        for header in ('12/21(화,점심)','2025년12월21일(월,점심)','12/21(월,저녁)','12/21 점심 12/22'):
            self.assertIsNone(collect.yoon_column([header],self.monday))
        self.assertEqual(collect.yoon_column(['2027년 1월 1일(금,점심)'],dt.date(2027,1,1)),0)
        self.assertIsNone(self.read([self.post()],headers=[(self.headers[1],)*2]))

    def test_newest_public_post_and_broken_photo(self):
        new = self.post(1,2)
        new['media'].insert(0,dict(type='image',url='https://a.kakaocdn.net/bad'))
        row = self.read([self.post(),new,dict(self.post(0),is_private=True)],headers=[OSError(),self.headers])
        self.assertEqual(row['slide'],2)
        self.assertTrue(row['post'].endswith('/2'))

    def test_cancellation_and_limits(self):
        notice = dict(self.post(0,2),media=[],contents=[dict(t='text',v='12월 21일(월) 점심 취소')])
        self.assertEqual(self.read([self.post(),notice])['closed'],['menu'])
        posts=[self.post(1,i) for i in range(9)]
        self.assertIsNone(self.read(posts,headers=[()]*8))
        post=self.post()
        post['media']*=13
        self.assertIsNone(self.read([post],headers=[()]*12))

    def test_review_and_cache_follow_original(self):
        row=self.read([self.post()])
        old=dict(row,menu='이전 · 메뉴 · 다른 · 사진')
        for k,v in [('post',row['post']+'2'),('column','left'),('slide',2),('image_sha256','a'*64)]:
            fresh=dict(row,menu='새 메뉴',**{k:v})
            self.assertEqual(prepare.merge(collect.YOON,row['date'],fresh,old,old),fresh)
