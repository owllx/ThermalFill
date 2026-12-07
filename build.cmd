@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"

echo ===============================================
echo  ThermalFill - build  (uses Windows built-in C# compiler)
echo ===============================================
echo.

rem ---- 1. find csc.exe -------------------------------------------------
set "CSC="
if exist "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not defined CSC if exist "%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not defined CSC (
  echo [X] csc.exe not found. Need .NET Framework 4.x ^(standard on Win10/11^).
  goto :fail
)
echo [1] compiler: !CSC!

rem ---- 2. find UIAutomation + WindowsBase ------------------------------
set "REFDIR="
for %%D in (
  "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF"
  "%WINDIR%\Microsoft.NET\Framework\v4.0.30319\WPF"
  "%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.0"
  "%ProgramFiles%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.0"
) do (
  if not defined REFDIR if exist "%%~D\UIAutomationClient.dll" if exist "%%~D\WindowsBase.dll" set "REFDIR=%%~D"
)

set "R_UIAC="
set "R_UIAT="
set "R_WBASE="
if defined REFDIR (
  set "R_UIAC=!REFDIR!\UIAutomationClient.dll"
  set "R_UIAT=!REFDIR!\UIAutomationTypes.dll"
  set "R_WBASE=!REFDIR!\WindowsBase.dll"
  echo [2] references: !REFDIR!
) else (
  echo [2] WPF folder not found, searching the GAC...
  for /f "delims=" %%F in ('dir /b /s "%WINDIR%\assembly\GAC_MSIL\UIAutomationClient\UIAutomationClient.dll" 2^>nul') do set "R_UIAC=%%F"
  for /f "delims=" %%F in ('dir /b /s "%WINDIR%\assembly\GAC_MSIL\UIAutomationTypes\UIAutomationTypes.dll" 2^>nul') do set "R_UIAT=%%F"
  for /f "delims=" %%F in ('dir /b /s "%WINDIR%\assembly\GAC_MSIL\WindowsBase\WindowsBase.dll" 2^>nul') do set "R_WBASE=%%F"
  if not defined R_UIAC (
    for /f "delims=" %%F in ('dir /b /s "%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\UIAutomationClient\UIAutomationClient.dll" 2^>nul') do set "R_UIAC=%%F"
    for /f "delims=" %%F in ('dir /b /s "%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\UIAutomationTypes\UIAutomationTypes.dll" 2^>nul') do set "R_UIAT=%%F"
    for /f "delims=" %%F in ('dir /b /s "%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\WindowsBase\WindowsBase.dll" 2^>nul') do set "R_WBASE=%%F"
  )
)

if not defined R_UIAC ( echo [X] UIAutomationClient.dll not found. & goto :fail )
if not defined R_UIAT ( echo [X] UIAutomationTypes.dll not found. & goto :fail )
if not defined R_WBASE ( echo [X] WindowsBase.dll not found. & goto :fail )
echo     UIAutomationClient : !R_UIAC!
echo     UIAutomationTypes  : !R_UIAT!
echo     WindowsBase        : !R_WBASE!

rem ---- 3. source present ----------------------------------------------
if not exist "src\ThermalFill.cs" ( echo [X] src\ThermalFill.cs is missing in this folder. & goto :fail )

rem ---- 4. make sure the source is UTF-8 with BOM -----------------------
echo [3] normalising source encoding...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$p=Join-Path (Get-Location) 'src\ThermalFill.cs'; $b=[IO.File]::ReadAllBytes($p); if (-not ($b.Length -gt 2 -and $b[0] -eq 239 -and $b[1] -eq 187 -and $b[2] -eq 191)) { $t=[Text.Encoding]::UTF8.GetString($b); [IO.File]::WriteAllText($p,$t,(New-Object Text.UTF8Encoding $true)); 'BOM added' } else { 'BOM already present' }"

rem ---- 5. compile ------------------------------------------------------
echo [4] compiling...
if exist ThermalFill.exe del /q ThermalFill.exe
set "MAN="
if exist "src\ThermalFill.manifest" set "MAN=/win32manifest:src\ThermalFill.manifest"

"!CSC!" /nologo /target:winexe /platform:anycpu /optimize+ /out:ThermalFill.exe !MAN! ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:"!R_UIAC!" /r:"!R_UIAT!" /r:"!R_WBASE!" ^
  src\ThermalFill.cs

if not exist ThermalFill.exe (
  echo.
  echo [X] BUILD FAILED - see the compiler messages above.
  goto :fail
)

echo.
echo ===============================================
echo  OK: ThermalFill.exe
for %%S in (ThermalFill.exe) do echo  size: %%~zS bytes
echo ===============================================
echo.
echo Start it with a double click on ThermalFill.exe
echo.
pause
exit /b 0

:fail
echo.
pause
exit /b 1
