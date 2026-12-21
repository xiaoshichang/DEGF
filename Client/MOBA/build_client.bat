@echo off
setlocal
if not "%~1"=="Android" if not "%~1"=="Windows" goto usage
if not "%~2"=="Debug" if not "%~2"=="Release" goto usage
if not "%~3"=="" goto usage

for /f "usebackq tokens=2" %%V in ("%~dp0ProjectSettings\ProjectVersion.txt") do (
    if not defined UNITY_EDITOR set "UNITY_EDITOR=%ProgramFiles%\Unity\Hub\Editor\%%V\Editor\Unity.exe"
)
if "%~1"=="Android" goto android
"%UNITY_EDITOR%" -batchmode -quit -projectPath "%~dp0." -buildTarget win64 ^
    -executeMethod Assets.Scripts.DE.Client.Editor.Build.ClientBuilder.Build%~1%~2 ^
    -logFile "%TEMP%\DEGFMOBA-Unity.log"
exit /b %errorlevel%

:android
dotnet run -p:PublishAot=false --file "%~dp0..\Shared\DEFramework\Scripts\DE.Client.Editor\Editor\Build\AndroidBuild.cs" -- "%UNITY_EDITOR%" "%~dp0." BuildAndroid%~2
exit /b %errorlevel%

:usage
echo Usage: %~nx0 Android^|Windows Debug^|Release 1>&2
exit /b 2
