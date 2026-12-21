import datetime
import unittest
from unittest.mock import patch

import collect


def post(name, timestamp, count):
    edges = [{'node': {'display_url': f'https://a.cdninstagram.com/{name}/{i}'}} for i in range(count)]
    return dict(shortcode=name, taken_at_timestamp=timestamp, edge_sidecar_to_children={'edges': edges})


class LatestPost(unittest.TestCase):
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
