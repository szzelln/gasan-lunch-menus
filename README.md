# 직딩급식표

[웹사이트](https://lunch-menus-27257.web.app/) · [공개 식단](https://lunch-menus-27257.web.app/today.json) · [Windows 다운로드](https://lunch-menus-27257.web.app/JikdingGeupsikpyo-Windows.zip)

국내 구내식당 공개 게시물에서 날짜와 끼니를 확인해 식단을 수집합니다. 사진 인식 오류나 누락이 발생할 수 있습니다. 웹과 Windows 1.5.5부터는 Firebase Hosting에서 식단을 읽습니다. 앱은 같은 사이트에서 서명된 업데이트를 확인합니다.

## 운영

GitHub Actions의 직딩급식표 식단 배포는 한국 시각 매일 07:30과 08:30에 먼저 수집하고 09:00부터 13:00까지 30분 간격으로 예약됩니다. 13:01 이후에 시작된 예약 실행은 건너뜁니다. 당일 유효한 식단이 하나도 없으면 새 배포를 중단합니다.

수동 실행은 Actions → 직딩급식표 식단 배포 → Run workflow에서 main을 선택합니다. 웹이나 앱만 교체할 때는 preserve_feed를 선택하면 Firebase의 당일 식단을 그대로 사용합니다. 기본값은 새 수집입니다.

배포 작업에서만 단기 인증을 사용합니다. firebase.json은 site 디렉터리를 직접 게시합니다. 배포 직후 식단과 앱 버전 정보, ZIP이 생성 파일과 일치하는지 비교합니다.
