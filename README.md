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
  Ui/Theme.cs         색(웹 theme.js 와 같은 값) · 테마 전환
  Views/              Login · Main(달력·하루·알림) · MonthView(일정 막대 배치) · EventEditor · TodoEditor · Search · Settings
  Widgets/            DesktopPin(바탕화면 고정) · WidgetWindow · WidgetContent(오늘·다가오는 일정·할 일·주간·달력) · WidgetManager
build/release.ps1     배포 스크립트
```

## 개발
```
dotnet build ourShareCal_WIN
dotnet run --project ourShareCal_WIN
```
환경변수 `OURSHARECAL_API_URL` 로 서버 주소를 바꿀 수 있습니다 (예: `http://localhost:8787`).

## 배포
```
.\build\release.ps1 -Version 1.0.1            # 빌드 → 패키징 → R2 업로드
.\build\release.ps1 -Version 1.0.1 -NoUpload  # 패키징만 (build\releases)
```
- 결과: `OurShareCal-win-Setup.exe`(설치 파일), `OurShareCal-<ver>-full/delta.nupkg`, `releases.win.json` → R2 `calendar-app-releases/windows/`
- 서버(`routes/app.js`): `GET /app/windows/latest` · `/app/windows/download`(Setup.exe) · `/app/windows/:file`(업데이트 피드)
- 웹: Windows 브라우저에서 상단 '앱 설치' 배너 (`src/shared/AppBanners.js`)
- 코드 서명을 하지 않으면 SmartScreen 경고가 납니다 (`vpk pack --signParams` 또는 Azure Trusted Signing)
