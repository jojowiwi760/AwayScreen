# AwayScreen 暫離螢幕保護程式（Windows / macOS 雙平台）

專為辦公室雙／多螢幕設計的輕量級「暫離螢幕保護程式」（支援 Windows `.exe` 與 macOS `.app`，另附單檔網頁版 `restroom-screensaver.html`）。常駐工作列與系統匣，讓你在離開座位前用最少操作即可全螢幕顯示超明顯的大字樣。

> Built with **Gemini** (Google).

## 核心功能

- **多螢幕同步全螢幕**：自動偵測所有連接的螢幕（雙螢幕／三螢幕），同時全螢幕顯示暫離狀態。
- **快速選單與一鍵模式**：
  - 一般模式：點工作列／Dock 圖示 → 點選狀態（如「🚻 上廁所」、「🍱 去吃飯」）→ 立即全螢幕。
  - 一鍵模式：設定預設狀態後，點工作列圖示或按全域快捷鍵（Windows 預設 `Ctrl + Alt + L`）直接進入暫離。
- **直覺清單管理**：
  - 在快速選單按鈕上**按右鍵**：直接「編輯此項目」、「設為／取消一鍵開啟預設」或「刪除」。
  - 在快速選單按鈕上**長按 0.2 秒並拖曳**：其他按鈕會平滑推開讓位，放開自動儲存順序。
- **預設隱藏計時與置中排版**：預設隱藏「離開時間／已暫離」計時（可隨時於設定或控制列開啟），隱藏時文字自動完全置中。
- **自訂 Emoji 與影片／圖片背景**：點擊 Emoji 輸入框自動開啟選單；各狀態可匯入 `MP4`、`WebM`、`MOV`、`GIF`、`PNG`、`JPG`、`WebP` 等作為全螢幕背景。

---

## Windows 桌面版（`AwayScreenDesktop/`）

使用 Windows 10 / 11 內建 `.NET Framework 4.x` 編譯器（**不需安裝 Visual Studio、Node.js 或 Rust**）。

1. 進入 `AwayScreenDesktop/` 資料夾，點兩下執行 **`build.bat`**。
2. 腳本會自動下載微軟官方 `Microsoft.Web.WebView2` 元件，數秒後在同資料夾產出免安裝單一執行檔 **`AwayScreen.exe`**。
3. 對 `AwayScreen.exe` 按右鍵 →「釘選到工作列」或「釘選到開始畫面」（亦可於程式的「詳細設定 → 釘選與捷徑工具」一鍵建立捷徑）。

---

## macOS 原生版（`AwayScreenMac/`）

使用 macOS 原生 Swift + `WKWebView` 開發，可固定在下方 **Dock** 與右上角 **Menu Bar**。

1. 進入 `AwayScreenMac/` 資料夾，對 **`build_mac.command`** 按右鍵 →「打開」（若提示未安裝命令列工具，系統會自動跳出安裝視窗，裝完再執行一次即可）。
2. 建置完成後會在同資料夾產生帶有專屬馬桶圖示的 **`AwayScreen.app`**。
3. 將 `AwayScreen.app` 拖進「應用程式」或下方 **Dock** 固定即可日常使用。
