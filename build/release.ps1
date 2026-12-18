<#
.SYNOPSIS
  Windows 앱 배포: 빌드 → Velopack 패키징(설치 파일 + 업데이트 패키지) → R2 업로드

.EXAMPLE
  .\build\release.ps1 -Version 1.0.1
  .\build\release.ps1 -Version 1.0.1 -NoUpload     # 패키징만 (build\releases 에 결과)

.NOTES
  - 버전은 SemVer(1.2.3). 이전보다 커야 앱이 업데이트로 인식한다.
  - 업로드는 schedule-sharing-app\server\calendar-back 의 wrangler 로그인 정보를 쓴다 (Android 배포와 같음).
  - R2 버킷 calendar-app-releases 의 windows/ 아래에 올라가고, 서버가 /app/windows/* 로 내려준다.
  - releases.win.json 을 마지막에 올려서, 업로드 중에 앱이 반쯤 올라간 버전을 받지 않게 한다.
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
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

if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "버전은 1.2.3 형식이어야 합니다: $Version" }

# 1) vpk (Velopack CLI)
if (-not (Get-Command vpk -ErrorAction SilentlyContinue)) {
    Write-Host '[vpk 설치]'
    dotnet tool update -g vpk
    if ($LASTEXITCODE -ne 0) { throw 'vpk 설치 실패' }
}

# 2) 빌드 (.NET 런타임 포함 → 사용자 PC 에 .NET 설치 필요 없음)
Write-Host "[빌드] $Version"
if (Test-Path $publish) { Remove-Item -Recurse -Force $publish }
dotnet publish $project -c Release -r win-x64 --self-contained true -p:Version=$Version -p:PublishSingleFile=false -o $publish
if ($LASTEXITCODE -ne 0) { throw '빌드 실패' }

# 3) 이전 버전 받기 (차분 업데이트 패키지를 만들려고). 처음 배포면 없음
New-Item -ItemType Directory -Force $releases | Out-Null
vpk download http --url $FeedUrl -o $releases 2>$null
if ($LASTEXITCODE -ne 0) { Write-Host '(이전 버전 없음 - 첫 배포)' }

# 4) 패키징 → OurShareCal-win-Setup.exe, OurShareCal-<ver>-full.nupkg, -delta.nupkg, releases.win.json
Write-Host '[패키징]'
vpk pack -u OurShareCal -v $Version -p $publish -e OurShareCal.exe -o $releases `
    --packTitle '우리 공유 캘린더' --packAuthors 'OurShareCal' --icon (Join-Path $root 'ourShareCal_WIN\Assets\app.ico')
if ($LASTEXITCODE -ne 0) { throw '패키징 실패' }

if ($NoUpload) {
    Write-Host "완료 (업로드 안 함): $releases"
    return
}

# 5) 업로드: 이번 버전 패키지 → 설치 파일 → 피드(마지막)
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
