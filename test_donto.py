import datetime
import unittest
from unittest.mock import patch

import collect


def post(name, timestamp, count):
    edges = [{'node': {'display_url': f'https://a.cdninstagram.com/{name}/{i}'}} for i in range(count)]
    return dict(shortcode=name, taken_at_timestamp=timestamp, edge_sidecar_to_children={'edges': edges})


class LatestPost(unittest.TestCase):
    def test_compact_board_uses_column_dates_and_separate_meals(self):
        labels=['식단표','', '12.22 (화요일)','12.23 (수요일)']
        day=datetime.date(2026,12,23)
        foods=['중 식','고기짜장&면\n계란국\n탕수육\n단무지','석 식','초밥\n미소된장국']
        with patch.object(collect,'ocr',side_effect=labels+foods) as read:
            row=collect.donto_columns(None,day,'post',1)
            self.assertEqual(row['menu'],'고기짜장&면 · 계란국 · 탕수육 · 단무지')
            self.assertEqual(row['dinner'],'초밥 · 미소된장국')
            for call in read.call_args_list[4:]:
                self.assertGreater(call.args[1][0],.5)
            self.assertLess(read.call_args_list[5].args[1][3],read.call_args_list[7].args[1][1])
        for headers in [labels[:-1]+['12.23 (화요일)'],['','',labels[-1],labels[-1]],['']*4]:
            with patch.object(collect,'ocr',side_effect=headers):
                self.assertIsNone(collect.donto_columns(None,day,'post',1))

    def read(self, readings):
        pinned, latest = post('pinned', 1, 1), post('latest', 3, 2)
        with patch.object(collect, 'TODAY', datetime.date(2026, 12, 16)), \
             patch.object(collect, 'get') as fetch, patch.object(collect.Image, 'open'), \
             patch.object(collect, 'ocr', side_effect=readings):
            fetch.return_value.content = b"image"
            row = collect.carousel([pinned, latest, post('old', 2, 1)])
            self.assertEqual([c.args[0] for c in fetch.call_args_list],
                             ['https://a.cdninstagram.com/latest/0', 'https://a.cdninstagram.com/latest/1'])
            return row

    def test_second_slide_lunch_only(self):
        row = self.read(['12월 15일', '2026년 12월 16일', '중식\n김치국\n동파육\n과일\n샐러드', '석식\n굴국밥\n석박지\n셀프바'])
        self.assertEqual(row['menu'], '김치국 · 동파육 · 과일 · 샐러드')
        self.assertEqual(row['slide'], 2)
        self.assertEqual(row['dinner'], '굴국밥 · 석박지')
        self.assertTrue(row['post'].endswith('/p/latest/'))

    def test_no_fallback(self):
        self.assertIsNone(self.read(['12월 15일', '2025년 12월 16일']))
        self.assertIsNone(self.read(['12월 16일', '석식\n저녁메뉴', '', '12월 17일']))
        self.assertIsNone(collect.carousel([]))

    def test_two_day_board(self):
        labels=['12.21 (월요일)','12.22 (화요일)']
        for day in (21,22):
            with patch.object(collect,'ocr',side_effect=labels+['중 식','잡곡밥\n감자탕\n샐러드\n배추김치','석 식','만두전골\n석박지']) as read:
                row=collect.donto_columns(None,datetime.date(2026,12,day),'post',1)
                self.assertEqual(row['dinner'],'만두전골 · 석박지')
                self.assertEqual(row['menu'],'잡곡밥 · 감자탕 · 샐러드 · 배추김치')
                self.assertEqual(read.call_args_list[3].args[1][0]>.5,day==22)
        for headers in [labels,[labels[0],labels[0]],['12.21 (화요일)','']]:
            with patch.object(collect,'ocr',side_effect=headers):
                target=23 if headers==labels else 21
                self.assertIsNone(collect.donto_columns(None,datetime.date(2026,12,target),'post',1))
