import unittest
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
