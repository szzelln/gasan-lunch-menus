import datetime
import json
from pathlib import Path
import unittest
from unittest.mock import patch

import collect


class CasaAlbum(unittest.TestCase):
    def test_shifted_grid_and_blank_photos(self):
        from PIL import Image, ImageDraw
        for offset in (0,25,-18):
            image = Image.new('RGB',(1000,700),'white')
            draw = ImageDraw.Draw(image)
            left,top = 100+offset,310+offset
            draw.rectangle((left,top,left+190,top+230),outline='black')
            draw.line((left,top+14,left+190,top+14),fill='black')
            for i in range(8):
                y=top+19+25*i
                draw.rectangle((left+40,y,left+150,y+10),fill='black')
            panel=collect.casa_table.locate(image,False)
            self.assertEqual(len(panel[2]),8)
        self.assertIsNone(collect.casa_table.locate(Image.new('RGB',(800,600)),False))

    def test_verified_photo_shortcut_requires_matching_identity(self):
        import hashlib
        import io
        board = io.BytesIO()
        collect.Image.new('RGB',(800,600)).save(board,'PNG')
        raw = board.getvalue()
        digest = hashlib.sha256(raw).hexdigest()
        photo = dict(type='image',url='https://a.kakaocdn.net/board')
        day = datetime.date(2026,12,22)
        post = 'https://pf.kakao.com/_Bxebxon/123'
        review = dict(date=str(day),post=post,menu='국밥',dinner='국수',slide=2,
                      dinner_slide=2,menu_sha256=digest,dinner_sha256=digest)
        with patch.object(collect,'get') as fetch, patch.object(collect,'casa_panel',return_value=None) as panel:
            fetch.return_value.content = raw
            row = collect.casa_menu([photo,photo],post,day,review=review)
            self.assertEqual(row,review)
            panel.assert_not_called()
            self.assertEqual(fetch.call_count,1)
            caption='12월 23일 수요일 메뉴'
            self.assertIsNone(collect.casa_menu([photo,photo],post,day,caption))
            self.assertEqual(collect.casa_menu([photo,photo],post,day,caption,review),review)
            changed=dict(review,menu_sha256='0'*64)
            partial=collect.casa_menu([photo,photo],post,day,caption,changed)
            self.assertFalse(partial['menu'])
            self.assertEqual(partial['dinner'],review['dinner'])
            panel.assert_not_called()
            for change in (dict(post=post+'4'),dict(date='2026-12-21'),
                           dict(menu_sha256='a'*64),dict(slide=3)):
                row = collect.casa_menu([photo,photo],post,day,review=dict(review,**change))
                self.assertFalse(row and row.get('menu'))

    def test_shared_states(self):
        cases = json.loads(Path(__file__).with_name('casa_cases.json').read_text(encoding='utf8'))
        for case in cases['dates']:
            day = datetime.date.fromisoformat(case['day'])
            self.assertEqual(collect.casa_table.date_matches(case['header'],day),case['expected'],case)
        for case in cases['states']:
            self.assertEqual(collect.missing_state(case['post'],case['failed'],case['table']),case['expected'])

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
            day = datetime.date(2026, 12, 22)
            self.assertEqual(collect.casa_menu(media, 'post', day, '12월 23일 화요일 메뉴'), row)
            self.assertIsNone(collect.casa_menu(media, 'post', day, '12월 23일 수요일 메뉴'))

            self.assertIsNone(collect.casa_menu(media, 'post', datetime.date(2026, 12, 2)))

    def test_retries_only_unresolved_rows(self):
        calls = []
        def read(image,box,scale,mode):
            calls.append(box)
            return '국밥' if box != 1 or scale > 3 else ''
        self.assertEqual(collect.casa_table.read_rows(None,range(4),read),['국밥']*4)
        self.assertEqual(calls,[0,0,1,1,1,2,2,3,3])
        def disagree(image,box,scale,mode):
            return {3:'국밥',4:'쌀밥',5:'비빔밥'}[scale]
        self.assertEqual(collect.casa_table.read_rows(None,range(4),disagree),[])

    def test_broken_photo_and_connection_are_distinct(self):
        day = collect.TODAY
        post = dict(id=1,status='published',published_at=int(collect.time.time()*1000),
                    contents=[dict(t='text',v=day.strftime('%m월 %d일 메뉴'))],
                    media=[dict(type='image',url='https://a.kakaocdn.net/1')])
        with patch.object(collect,'get') as fetch:
            fetch.return_value.json.return_value = {'items':[post]}
            fetch.return_value.content = b'broken'
            self.assertEqual(collect.collect(3,day)[1]['status']['menu'],'posted')
            fetch.side_effect = collect.requests.ConnectionError()
            self.assertEqual(collect.collect(3,day)[1]['status']['menu'],'connection')

    def test_public_text_corrections(self):
        for restaurant, raw, expected in [
            (0, '짝두기 · 김치국 · 고그11]때', '깍두기 · 김치국'),
            (1, '짜샤이무짐/김지', '짜샤이무침 · 김치'),
            (2, '수육/세우짓 · 양념잎지', '수육/새우젓 · 양념깻잎지'),
            (2, '수육/세우젓 · 물미역/초장', '수육/새우젓 · 물미역/초장'),
        ]:
            self.assertEqual(collect.correct_menu(raw, restaurant), expected)
            self.assertEqual(collect.correct_menu(expected, restaurant), expected)
