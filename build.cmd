@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Install Microsoft .NET Framework 4.8 and try again.
  exit /b 1
)
if not exist dist mkdir dist
cd src || exit /b 1
"%CSC%" /target:winexe "/out:..\dist\Summoning Key.exe" @build.rsp || exit /b 1
copy /y "..\docs\Guide.txt" "..\dist\Guide.txt" >nul || exit /b 1
copy /y "..\docs\Start Here.txt" "..\dist\Start Here.txt" >nul || exit /b 1
copy /y "SummoningKey.ico" "..\dist\SummoningKey.ico" >nul || exit /b 1
echo Built dist\Summoning Key.exe
if /i not "%~1"=="test" exit /b 0
"%CSC%" /target:exe /main:SummoningKey.Checks /out:..\dist\Checks.exe @build.rsp Checks.cs || exit /b 1
cd ..\dist || exit /b 1
Checks.exe || exit /b 1
Checks.exe --install || exit /b 1
echo Offline checks passed.
