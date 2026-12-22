@echo off
setlocal EnableExtensions DisableDelayedExpansion
for /f "tokens=2 delims=:" %%P in ('chcp') do set "oldCP=%%P"
chcp 65001 >nul

rem ================== 用户设置（请用 UTF-8 无 BOM 保存）==================
rem 程序路径
set "APP_PATH=C:\Program Files (x86)\noMeiryoUI\noMeiryoUI.exe"
rem 字体名称：填写字体选择窗口中的名称，不要附加字号
set "FONT_NAME=Noto Sans SC Medium"
rem 字号单位为磅，字重400为常规，500为中等，700为粗体
set "FONT_SIZE=9"
set "FONT_WEIGHT=500"
rem ================== 以下代码通常无需修改 ==============================

if defined oldCP chcp %oldCP% >nul
set "options=-set"
if "%~1"=="" goto ready
if /i "%~1"=="/preview" (
    set "options="
    goto ready
)
if /i "%~1"=="/force" (
    set "options=-set -force"
    goto ready
)
echo Usage: %~nx0 [/preview ^| /force]
exit /b 2

:ready
if not exist "%APP_PATH%" (
    echo Cannot find "%APP_PATH%".
    pause
    exit /b 1
)
if not defined TEMP goto tempError
set "ini=%TEMP%\noMeiryoUI-%RANDOM%-%RANDOM%-%RANDOM%.ini"
if exist "%ini%" goto tempError
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command ^
  "$ErrorActionPreference='Stop'; $name=$env:FONT_NAME.Trim();" ^
  "if (!$name -or $name.Length -gt 31) {throw 'FONT_NAME must contain 1 to 31 characters.'};" ^
  "if ($env:FONT_SIZE -notmatch '^[1-9][0-9]*$' -or $env:FONT_WEIGHT -notmatch '^([1-9][0-9]{0,2}|1000)$') {throw 'Check FONT_SIZE and FONT_WEIGHT.'};" ^
  "$lines=foreach ($s in 'TitleFont','IconFont','PaletteFont','HintFont','MessageFont','MenuFont') {" ^
  "'['+$s+']'; 'FaceName='+$name; 'Height='+$env:FONT_SIZE; 'Weight='+$env:FONT_WEIGHT;" ^
  "'Width=0'; 'Escapement=0'; 'Orientation=0'; 'Italic=0'; 'Underline=0'; 'StrikeOut=0';" ^
  "'CharSet=128'; 'OutPrecision=3'; 'ClipPrecision=2'; 'Quality=1'; 'PitchAndFamily=34'; '' };" ^
  "[IO.File]::WriteAllLines($env:ini,[string[]]$lines,[Text.Encoding]::Unicode)"
if errorlevel 1 goto tempError
if not exist "%ini%" goto tempError
"%APP_PATH%" "%ini%" %options%
set "result=%errorlevel%"
del /q "%ini%"
if not "%result%"=="0" (
    echo noMeiryoUI returned code %result%.
    pause
)
exit /b %result%

:tempError
echo Cannot create the noMeiryoUI profile. Check the settings above and TEMP.
pause
exit /b 1
