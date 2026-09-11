@ECHO OFF
SETLOCAL ENABLEDELAYEDEXPANSION

REM CODED ON SHIFT-JIS

SET OBJ=ScreenRecorder.exe

SET EXE="C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
SET REF="C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"

SET TYP=/t:winexe
SET ICO=-win32icon:app.ico

SET DLL=/r:%REF%\PresentationCore.dll
SET DLL=%DLL% /r:%REF%\PresentationFramework.dll
SET DLL=%DLL% /r:%REF%\WindowsBase.dll

SET OUT=/out:%OBJ%

REM --- プロセスが動いていれば終了 ---
TASKLIST /FI "IMAGENAME eq %OBJ%" | FINDSTR /I %OBJ% >NUL
IF %ERRORLEVEL%==0 (
  TASKKILL /F /IM %OBJ%
)

REM --- 埋め込みリソース ---
SET RES=
FOR %%F IN (resources/*.*) DO (
    SET RES=!RES! /res:resources\%%F
)

REM --- コンパイル ---
%EXE% /nologo %ICO% %TYP% %OUT% %DLL% %RES% /o src\*.cs

IF ERRORLEVEL 1 (
  ECHO.
  ECHO ************************
  ECHO ***  コンパイルエラー  ***
  ECHO ************************
  ECHO.
) ELSE (
  ECHO.
  ECHO ***************************
  ECHO コンパイルは正常終了しました。
  ECHO ***************************
  ECHO.
)