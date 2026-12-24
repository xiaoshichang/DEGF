@echo off
setlocal
pushd "%~dp0.." || exit /b 2
set "REPORT=%CD%\..\.local\MOBA\BattleTests\report.html"
set "TOOL=Moba.Battle.Tools\Moba.Battle.Tools.csproj"

dotnet build "%TOOL%" -c Debug --nologo -v:q
if errorlevel 1 goto error

dotnet run --no-build --project "%TOOL%" -c Debug -- report "%CD%\Moba.Battle.Tests" "%REPORT%"
set "RESULT=%errorlevel%"
if %RESULT% GEQ 2 goto error
if /i not "%~1"=="--no-open" start "" "%REPORT%"
popd
exit /b %RESULT%

:error
echo Battle tests could not finish. No new report was generated.
popd
exit /b 2
