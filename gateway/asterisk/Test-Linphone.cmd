@echo off
pushd "%~dp0"
"%SystemRoot%\System32\wsl.exe" -d Ubuntu -e bash ./ring.sh
popd
pause
