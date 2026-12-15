@echo off
chcp 65001 >nul
setlocal enabledelayedexpansion

echo ==================================================
echo   AwayScreen 暫離螢幕保護程式 - 一鍵建置工具
echo ==================================================
echo.

set "ROOT=%~dp0"
set "CACHE=%ROOT%.build_cache"
set "PKG_ZIP=%CACHE%\webview2.zip"
set "PKG_DIR=%CACHE%\webview2"

if not exist "%CACHE%" mkdir "%CACHE%"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo [錯誤] 找不到系統內建 .NET Framework 4.x 編譯器 csc.exe。
    pause
    exit /b 1
)

if not exist "%PKG_DIR%\lib\net462\Microsoft.Web.WebView2.WinForms.dll" (
    echo [1/3] 正在下載 Microsoft.Web.WebView2 元件...
    powershell -NoProfile -ExecutionPolicy Bypass -Command "$ProgressPreference = 'SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12; Invoke-WebRequest -Uri 'https://www.nuget.org/api/v2/package/Microsoft.Web.WebView2' -OutFile '%PKG_ZIP%' -UseBasicParsing; Expand-Archive -Path '%PKG_ZIP%' -DestinationPath '%PKG_DIR%' -Force"
    if errorlevel 1 (
        echo [錯誤] 下載 WebView2 元件失敗，請確認網路連線後重試。
        pause
        exit /b 1
    )
) else (
    echo [1/3] 已快取 Microsoft.Web.WebView2 元件，略過下載。
)

set "CORE_DLL=%PKG_DIR%\lib\net462\Microsoft.Web.WebView2.Core.dll"
set "WINFORMS_DLL=%PKG_DIR%\lib\net462\Microsoft.Web.WebView2.WinForms.dll"
set "LOADER_DLL=%PKG_DIR%\runtimes\win-x64\native\WebView2Loader.dll"

if not exist "%CORE_DLL%" (
    set "CORE_DLL=%PKG_DIR%\lib\net45\Microsoft.Web.WebView2.Core.dll"
    set "WINFORMS_DLL=%PKG_DIR%\lib\net45\Microsoft.Web.WebView2.WinForms.dll"
)

if not exist "%CORE_DLL%" (
    echo [錯誤] 找不到 WebView2 DLL 檔案，請刪除 .build_cache 後重試。
    pause
    exit /b 1
)

echo [2/3] 正在編譯單一執行檔 AwayScreen.exe ...

"%CSC%" /nologo /optimize+ /target:winexe /platform:x64 ^
  /out:"%ROOT%AwayScreen.exe" ^
  /win32icon:"%ROOT%assets\app.ico" ^
  /reference:"System.Windows.Forms.dll" ^
  /reference:"System.Drawing.dll" ^
  /reference:"System.Web.Extensions.dll" ^
  /reference:"%CORE_DLL%" ^
  /reference:"%WINFORMS_DLL%" ^
  /resource:"%ROOT%ui\away.html",away.html ^
  /resource:"%ROOT%ui\quickmenu.html",quickmenu.html ^
  /resource:"%ROOT%ui\settings.html",settings.html ^
  /resource:"%ROOT%assets\app.ico",app.ico ^
  /resource:"%CORE_DLL%",Microsoft.Web.WebView2.Core.dll ^
  /resource:"%WINFORMS_DLL%",Microsoft.Web.WebView2.WinForms.dll ^
  /resource:"%LOADER_DLL%",WebView2Loader.dll ^
  "%ROOT%src\Program.cs"

if errorlevel 1 (
    echo.
    echo [錯誤] 編譯失敗，請檢查上方錯誤訊息。
    pause
    exit /b 1
)

echo [3/3] 建置完成！
echo.
echo 輸出檔案：%ROOT%AwayScreen.exe
echo 說明：此為免安裝單一執行檔，可直接複製到任何資料夾並釘選至工作列。
echo.
pause
