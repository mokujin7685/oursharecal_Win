# 우리 공유 캘린더 - Windows 앱 (WPF)

`schedule-sharing-app/client/calendar-front`(Expo 웹·Android)의 Windows 전용 네이티브 앱. 같은 서버(calendar-back)를 씁니다.

- .NET 10 WPF (Fluent 테마, 라이트/다크) · 트레이 상주 · 바탕화면 위젯 · Velopack 자동 업데이트
- 토큰은 DPAPI 로 암호화해 `%LocalAppData%\OurShareCal\data\session.bin` 에 저장 (설정·캐시도 같은 폴더)
- User-Agent 에 `Mozilla` 가 없어 서버는 네이티브 앱(mobile)으로 보고 세션을 만료시키지 않습니다

## 폴더
```
ourShareCal_WIN/
  Program.cs          Velopack 훅 · 중복 실행 방지(두 번째 실행 → 기존 창 띄우기)
  App.xaml(.cs)       시작 흐름 · 트레이 메뉴 · 알림 확인(60초) · 업데이트 확인(6시간)
  Core/               ApiClient(REST) · Models · Session · Storage(토큰·설정·캐시) · DateUtil(음력) · Holidays · SystemIntegration(자동 실행·업데이트)
  Core/Chat.cs        대화 REST + 웹소켓 실시간(ChatStore) · Weather(Open-Meteo·Nominatim) · Kakao(WebView2 로그인)
  Ui/                 Theme(웹 global.css HSL 그대로) · Kit(K.* 화면 조각) · Parts(Modal·Dialogs·Avatar·Img) · Icons(lucide, Icons.g.cs)
  Views/              MainWindow(벤토·달력·패널) · CalendarGrid · SidePanel(Summary·알림) · ChatView · EventViews(등록·상세·댓글·하루·할 일)
                      Nav(Quick·검색·월 고르기·설명서/패치노트) · SettingsModal · GroupModals · LoginWindow(카카오·회원가입·비밀번호 찾기)
  Widgets/            DesktopPin(바탕화면 고정) · WidgetWindow · WidgetContent(오늘·다가오는 일정·할 일·주간·달력) · WidgetManager
build/release.ps1     배포 스크립트
```

## 개발
```
dotnet build ourShareCal_WIN
dotnet run --project ourShareCal_WIN
```
환경변수
- `OURSHARECAL_API_URL` 서버 주소 (예: `http://localhost:8787`)
- `OURSHARECAL_THEME` = light | dark (저장된 설정 대신)
- `OURSHARECAL_DEBUG_OPEN` = chat | room | noti | settings:<page> | new | event | day | search | month | login (시작하자마자 그 화면)
- 스크린샷: `THEME=light tools/run-shot.sh settings:account shot` → `build/shots/shot.png`

웹 내용 다시 가져오기 (웹 클라이언트 폴더를 인자로)
- `node tools/gen-icons.mjs <calendar-front>` → `Ui/Icons.g.cs` (lucide 아이콘)
- `node tools/gen-content.mjs <calendar-front>` → `Assets/content.json` (사용설명서·패치노트·인사말)

## 배포
```
.\build\release.ps1            # 웹 패치노트 버전(1.YY.MM.DD)으로 빌드 → 패키징 → R2 업로드
.\build\release.ps1 -NoUpload  # 패키징만 (build\releases)
# 버전은 웹과 같다. 패키지는 1.YY.MMDDNN (NN = 같은 날 배포 번호), 앱 화면엔 1.YY.MM.DD
```
- 결과: `OurShareCal-win-Setup.exe`(설치 파일), `OurShareCal-<ver>-full/delta.nupkg`, `releases.win.json` → R2 `calendar-app-releases/windows/`
- 서버(`routes/app.js`): `GET /app/windows/latest` · `/app/windows/download`(Setup.exe) · `/app/windows/:file`(업데이트 피드)
- 웹: Windows 브라우저에서 상단 '앱 설치' 배너 (`src/shared/AppBanners.js`)
- 코드 서명을 하지 않으면 SmartScreen 경고가 납니다 (`vpk pack --signParams` 또는 Azure Trusted Signing)
