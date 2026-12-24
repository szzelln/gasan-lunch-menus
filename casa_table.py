"""Locate ruled Casa meal columns and read only the rows inside them."""
import datetime as dt
import re
from collections import Counter
from PIL import Image, ImageChops


def date_parts(text):
    text = re.sub(r'\s+', '', text)
    pattern = r'(?<!\d)(?:(20\d\d)[년./-])?(\d{1,2})[월./-](\d{1,2})(?!\d)일?(?:\(?([월화수목금토일]))?'
    # Only three digits before the weekday can contain a spurious trailing 2.
    text = re.sub(r'(월\d{2})2(?=[월화수목금토일])', r'\1일', text)
    return re.findall(pattern, text)


def caption_has_wrong_weekday(text, day):
    dates = date_parts(text)
    if len(dates) != 1 or not dates[0][3]:
        return False
    year, month, number, weekday = dates[0]
    try:
        declared = dt.date(int(year) if year else day.year, int(month), int(number))
    except ValueError:
        return False
    return abs((declared - day).days) <= 1 and weekday != '월화수목금토일'[declared.weekday()]


def date_matches(text, day, optional=False):
    dates = date_parts(text)
    if not dates:
        return optional
    if len(dates) != 1:
        return False
    year, month, number, weekday = dates[0]
    return (not year or int(year) == day.year) and (int(month), int(number)) == (day.month, day.day) and (
        not weekday or weekday == '월화수목금토일'[day.weekday()])


def projection(image, horizontal):
    size = (1, image.height) if horizontal else (image.width, 1)
    return image.resize(size, Image.Resampling.BOX).tobytes()


def rules(green, dx, dy):
    neighbours = ImageChops.darker(ImageChops.offset(green, dx, dy), ImageChops.offset(green, -dx, -dy))
    return ImageChops.subtract(neighbours, green).point(lambda v: 255 if v > 24 else 0)


def locate(image, dinner):
    if not isinstance(image, Image.Image) or image.width < 500 or image.height < 400:
        return None
    w, h = image.size
    x = round(w * (.32 if dinner else .045))
    y = round(h * .35)
    region = image.crop((x, y, round(w * (.62 if dinner else .34)), round(h * .93)))
    green = region.getchannel('G')
    step = max(1, round(h / 540))
    vertical = projection(rules(green, step+1, 0), False)
    peaks = [i for i,v in enumerate(vertical) if v >= 35 and 4 <= i < region.width-4
             and v == max(vertical[i-4:i+5])]
    pairs = [(a,b) for a in peaks for b in peaks if .125*w < b-a < .24*w]
    if pairs:
        left,right = max(pairs, key=lambda p: vertical[p[0]] + vertical[p[1]])
    else:
        # Tilt can spread a vertical rule over several columns.
        a,b = (.385,.555) if dinner else (.133,.312)
        left,right = round(w*a)-x,round(w*b)-x
    width = right-left
    pad = round(width*.05)
    inside = region.crop((left+pad, 0, right-pad, region.height))
    horizontal = projection(rules(inside.getchannel('G'), 0, step), True)
    lines = [i for i,v in enumerate(horizontal) if v >= 39 and step <= i < len(horizontal)-step]
    headers = [(a,b) for a in lines for b in lines if .048*width < b-a < .096*width and y+a < .60*h]
    if not headers:
        return None
    top,mid = max(headers, key=lambda p: horizontal[p[0]]+horizontal[p[1]])
    ends = [i for i in lines if 1.01*width < i-mid < 1.29*width]
    if not ends:
        return None
    bottom = max(ends, key=lambda i: horizontal[i])
    ink = ImageChops.darker(inside.getchannel('R'), inside.getchannel('G'))
    ink = ImageChops.darker(ink, inside.getchannel('B')).point(lambda v: 255 if v < 146 else 0)
    counts = projection(ink, True)
    rows = []
    start = None
    for i in range(mid+step, bottom):
        if i < bottom-step and counts[i] >= 7:
            if start is None:
                start = i
        elif start is not None:
            if i-start >= .006*h:
                rows.append((start,i))
            start = None

    def box(a,b):
        return ((x+left+pad)/w, (y+a)/h, (x+right-pad)/w, (y+b)/h)
    return box(top+1,mid-1), box(mid+step,bottom-step), [box(a,b) for a,b in rows]


def food(raw):
    value = re.sub(r'\s+', '', raw).strip('.,:;|ㅣ')
    if re.search('월|아이스크림|원두|탄산|원산지|변경|중식|석식', value) or value.endswith('&'):
        return None
    if re.fullmatch(r'[가-힣&/(),+]{2,28}', value) and re.search('[가-힣]', value):
        return value
    return None


def read_rows(image, boxes, ocr):
    if not 4 <= len(boxes) <= 20:
        return []
    result = []
    for box in boxes:
        votes = Counter()
        for scale in (3, 4, 5):
            value = food(ocr(image, box, scale, 7))
            if value:
                votes[value] += 1
                if votes[value] == 2:
                    result.append(value)
                    break
        else:
            return []
    return result
