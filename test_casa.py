import datetime
import unittest
from unittest.mock import patch

import collect


class CasaAlbum(unittest.TestCase):
    def test_menu_can_appear_anywhere(self):
        dates = datetime.date(2026, 12, 17)
        media = [{'type': 'image', 'url': f'https://a.kakaocdn.net/{i}'} for i in range(1, 14)]
        for slide in (1, 7, 11, 13):
            with self.subTest(slide=slide):
                def read(image, rect, *_):
                    if image != slide:
                        return '중식' if rect[1] == .396 else '12월 16일'
                    if rect[1] == .396:
                        return '중식' if rect[0] < .2 else '석식'
                    if rect[1] == .503:
                        return '12월 17일'
                    return '백미밥\n김치찌개\n돈가스\n깍두기'

                with patch.object(collect, 'get') as fetch, patch.object(collect.Image, 'open') as image, patch.object(collect, 'ocr', side_effect=read):
                    fetch.side_effect = lambda url: type('Photo', (), {'content': url.rsplit('/', 1)[1].encode()})()
                    image.side_effect = lambda stream: type('Image', (), {'convert': lambda _, mode: int(stream.read())})()
                    result = collect.casa_menu(media, 'post', dates)
                    self.assertEqual(result['slide'], slide)
                    self.assertEqual(result['dinner_slide'], slide)

    def test_wide_board_preserves_22_and_separates_meals(self):
        media = [{'type': 'image', 'url': 'https://a.kakaocdn.net/board'}]

        def read(image, rect, *_):
            meal = '중식' if rect[0] < .3 else '석식'
            if rect[1] == .300:
                return meal
            if rect[1] == .446:
                return '12월 22일(화) ' + meal
            self.assertEqual(rect[1], .469)
            return ('김치찌개' if meal == '중식' else '얼갈이국') + '\n백미밥\n배추김치\n샐러드'

        with patch.object(collect, 'get') as fetch, patch.object(collect, 'ocr', side_effect=read):
            import io
            board = io.BytesIO()
            collect.Image.new('RGB', (1673, 1080)).save(board, 'PNG')
            fetch.return_value.content = board.getvalue()
            row = collect.casa_menu(media, 'post', datetime.date(2026, 12, 22))
            self.assertTrue(row['menu'].startswith('김치찌개'))
            self.assertTrue(row['dinner'].startswith('얼갈이국'))
            self.assertIsNone(collect.casa_menu(media, 'post', datetime.date(2026, 12, 2)))

    def test_public_text_corrections(self):
        for restaurant, raw, expected in [
            (0, '짝두기 · 김치국 · 고그11]때', '깍두기 · 김치국'),
            (1, '짜샤이무짐/김지', '짜샤이무침 · 김치'),
            (2, '수육/세우짓 · 양념잎지', '수육/새우젓 · 양념깻잎지'),
            (2, '수육/세우젓 · 물미역/초장', '수육/새우젓 · 물미역/초장'),
        ]:
            self.assertEqual(collect.correct_menu(raw, restaurant), expected)
            self.assertEqual(collect.correct_menu(expected, restaurant), expected)
