import requests, re, datetime as dt
from playwright.sync_api import sync_playwright
def probe():
    print("KST", dt.datetime.now(dt.timezone(dt.timedelta(hours=9))))
    for key in ["_aKxdLs","_gdqxdn","_Bxebxon"]:
        try:
            resp=requests.get("https://pf.kakao.com/rocket-web/web/profiles/"+key+"/posts",timeout=10)
            print(key,resp.status_code,[(x["id"],len(x.get("media",[]))) for x in resp.json()["items"][:3]])
        except Exception as e: print(key,type(e).__name__)
    try:
        res=requests.get("https://xn--2e0bl1s.kr/cafeterias",timeout=10)
        print("directory",res.status_code,"돈토" in res.content.decode("utf8","replace"))
    except Exception as e: print(type(e).__name__)
    with sync_playwright() as pl:
        browser=pl.chromium.launch(channel="chrome")
        page=browser.new_page(locale="ko-KR",timezone_id="Asia/Seoul")
        page.goto("https://www.instagram.com/donto_gasan/",wait_until="domcontentloaded",timeout=30000)
        try: page.locator('a[href*="/p/"] img').first.wait_for(timeout=13000)
        except Exception: pass
        links=page.locator('a[href*="/p/"]')
        print("Instagram",page.title()[:60],page.url.split("?")[0],links.count())
        for a in links.all()[:3]: print(a.get_attribute("href"))
        browser.close()
if __name__=="__main__": probe()
