<#
.SYNOPSIS
  Windows 앱 배포: 빌드 → Velopack 패키징(설치 파일 + 업데이트 패키지) → R2 업로드

.EXAMPLE
  .\build\release.ps1 -Version 1.0.1
  .\build\release.ps1 -Version 1.0.1 -NoUpload     # 패키징만 (build\releases 에 결과)

.NOTES
  - 버전은 웹과 같다: 웹 patchNotes.js 맨 위 버전(1.YY.MM.DD). 먼저 tools/gen-content.mjs 로 패치노트·사용설명서도 웹과 맞춘다.
    Velopack 은 세 자리 SemVer 만 받아서 1.YY.MMDDNN 으로 묶는다 (NN = 같은 날 몇 번째 배포, 00부터).
    앱 화면에는 NN 을 뺀 1.YY.MM.DD 로 보인다 (AppInfo.Display).
  - 업로드는 schedule-sharing-app\server\calendar-back 의 wrangler 로그인 정보를 쓴다 (Android 배포와 같음).
  - R2 버킷 calendar-app-releases 의 windows/ 아래에 올라가고, 서버가 /app/windows/* 로 내려준다.
  - releases.win.json 을 마지막에 올려서, 업로드 중에 앱이 반쯤 올라간 버전을 받지 않게 한다.
#>
param(
    [string]$Version,
    [string]$Front = 'W:\WorkSpace\3.Source\Schedule_Sharing\schedule-sharing-app\client\calendar-front',
    [string]$Backend = 'W:\WorkSpace\3.Source\Schedule_Sharing\schedule-sharing-app\server\calendar-back',
    [string]$FeedUrl = 'https://calendar-back.hoonserverless.workers.dev/app/windows',
    [switch]$NoUpload
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'ourShareCal_WIN\ourShareCal_WIN.csproj'
$publish = Join-Path $PSScriptRoot 'publish'
$releases = Join-Path $PSScriptRoot 'releases'
$bucket = 'calendar-app-releases'

# 1) vpk (Velopack CLI)
if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    Write-Host '[vpk 설치]'
    dotnet tool update -g vpk
    if ($LASTEXITCODE -ne 0) { throw 'vpk 설치 실패' }
}

# 2) 이전 버전 받기 (차분 업데이트 패키지 + 같은 날 배포 번호 세기). 처음 배포면 없음
New-Item -ItemType Directory -Force $releases | Out-Null
vpk download http --url $FeedUrl -o $releases 2>$null
if ($LASTEXITCODE -ne 0) { Write-Host '(이전 버전 없음 - 첫 배포)' }

# 3) 웹 내용(패치노트·사용설명서·인사말) 가져오고 버전 정하기
node (Join-Path $root 'tools\gen-content.mjs') $Front
if ($LASTEXITCODE -ne 0) { throw '웹 내용 가져오기 실패' }
if (-not $Version) {
    $web = (Get-Content (Join-Path $root 'ourShareCal_WIN\Assets\content.json') -Raw -Encoding UTF8 | ConvertFrom-Json).patchNotes[0].version
    if ($web -notmatch '^(\d+)\.(\d+)\.(\d\d)\.(\d\d)$') { throw "웹 버전 형식이 1.YY.MM.DD 가 아닙니다: $web" }
    $base = "$($Matches[1]).$($Matches[2]).$($Matches[3])$($Matches[4])"
    # 같은 날 이미 낸 번호 다음 (서버 피드 + 이 PC 기록)
    $done = @()
    # Invoke-RestMethod 는 쓰지 않는다: 그 뒤 vpk pack 이 PowerShell 5.1 을 소리 없이 죽인다 (2026-12-19 확인)
    $feed = Join-Path $releases 'releases.win.json'
    if (Test-Path $feed) { $done += (Get-Content $feed -Raw | ConvertFrom-Json).Assets.Version }
    $done += Get-ChildItem $releases -Filter 'OurShareCal-*-full.nupkg' -ErrorAction SilentlyContinue | ForEach-Object { $_.Name -replace '^OurShareCal-(.+)-full\.nupkg$', '$1' }
    $n = ($done | Where-Object { $_ -like "${base}??" } | ForEach-Object { [int]$_.Substring($_.Length - 2) } | Measure-Object -Maximum).Maximum
    $Version = '{0}{1:00}' -f $base, $(if ($null -eq $n) { 0 } else { $n + 1 })
    Write-Host "[버전] 웹 $web → 패키지 $Version"
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "버전은 1.2.3 형식이어야 합니다: $Version" }

# 어셈블리·파일 버전은 자리마다 65535 이하 → 1.YY.MMDDNN 은 못 넣으니 1.YY.MM.DD 로
$asmVer = if ($Version -match '^(\d+)\.(\d+)\.(\d\d)(\d\d)\d\d$') { "$($Matches[1]).$($Matches[2]).$([int]$Matches[3]).$([int]$Matches[4])" } else { $Version }

# 4) 빌드 (.NET 런타임 포함 → 사용자 PC 에 .NET 설치 필요 없음)
Write-Host "[빌드] $Version"
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:Version=$Version -p:AssemblyVersion=$asmVer -p:FileVersion=$asmVer -p:PublishSingleFile=false -o $publish
if ($LASTEXITCODE -ne 0) { throw '빌드 실패' }


# 5) 패키징 → OurShareCal-win-Setup.exe, OurShareCal-<ver>-full.nupkg, -delta.nupkg, releases.win.json
Write-Host '[패키징]'
# PowerShell 5.1 은 Stop 일 때 프로그램이 stderr 에 쓴 경고(WRN)를 오류로 보고 멈춘다 → 결과는 $LASTEXITCODE 로만 본다
$ErrorActionPreference = 'Continue'
vpk pack -u OurShareCal -v $Version -p $publish -e OurShareCal.exe -o $releases `
    --packTitle '우리 공유 캘린더' --packAuthors 'OurShareCal' --icon (Join-Path $root 'ourShareCal_WIN\Assets\app.ico')
if ($LASTEXITCODE -ne 0) { throw "패키징 실패 (vpk 종료 코드 $LASTEXITCODE)" }

if ($NoUpload) {
    Write-Host "완료 (업로드 안 함): $releases"
    return
}

# 6) 업로드: 이번 버전 패키지 → 설치 파일 → 피드(마지막)
function Send-R2([string]$file, [string]$contentType) {
    $name = Split-Path -Leaf $file
    Write-Host "  ↑ windows/$name"
    Push-Location $Backend
    try {
        npx wrangler r2 object put "$bucket/windows/$name" --file $file --content-type $contentType --remote | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "업로드 실패: $name" }
    }
    finally { Pop-Location }
}

Write-Host '[업로드]'
Get-ChildItem $releases -Filter "OurShareCal-$Version-*.nupkg" | ForEach-Object { Send-R2 $_.FullName 'application/octet-stream' }
Send-R2 (Join-Path $releases 'OurShareCal-win-Setup.exe') 'application/vnd.microsoft.portable-executable'
Send-R2 (Join-Path $releases 'releases.win.json') 'application/json'
Write-Host "배포 완료: $Version  (다운로드: $FeedUrl/download)"
