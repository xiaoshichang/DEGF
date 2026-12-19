@echo off
setlocal
if "%~1"=="Android" (set "target=android") else if "%~1"=="Windows" (set "target=win64") else goto usage
if not "%~2"=="Debug" if not "%~2"=="Release" goto usage
if not "%~3"=="" goto usage

for /f "usebackq tokens=2" %%V in ("%~dp0ProjectSettings\ProjectVersion.txt") do (
    if not defined UNITY_EDITOR set "UNITY_EDITOR=%ProgramFiles%\Unity\Hub\Editor\%%V\Editor\Unity.exe"
)
"%UNITY_EDITOR%" -batchmode -quit -projectPath "%~dp0." -buildTarget %target% ^
    -executeMethod Assets.Scripts.DE.Client.Editor.Build.ClientBuilder.Build%~1%~2 ^
    -logFile "%TEMP%\DEGFMOBA-Unity.log"
exit /b %errorlevel%

:usage
echo Usage: %~nx0 Android^|Windows Debug^|Release 1>&2
exit /b 2
