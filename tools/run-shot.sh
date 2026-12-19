#!/bin/sh
# 사용: [THEME=light] tools/run-shot.sh <debug-open> <out-name> [wait]
cd "$(dirname "$0")/../ourShareCal_WIN"
taskkill //IM OurShareCal.exe //F >/dev/null 2>&1
sleep 2
powershell -NoProfile -Command "if ('${THEME:-}' -ne '') { \$env:OURSHARECAL_THEME='${THEME:-}' }; \$env:OURSHARECAL_DEBUG_OPEN='$1'; Start-Process -FilePath '.\bin\Debug\net10.0-windows10.0.19041.0\OurShareCal.exe'"
sleep ${3:-8}
powershell -NoProfile -ExecutionPolicy Bypass -File "../tools/shot.ps1" -Out "C:/Users/mes/source/repos/ourShareCal_WIN/build/shots/$2.png"
