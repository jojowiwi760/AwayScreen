# AwayScreen 暫離螢幕保護程式（macOS 原生版）

專為 Mac 設計的輕量級暫離工具，使用 macOS 原生 Swift + `WKWebView` 開發，可固定在下方 **Dock（程式塢）** 與右上角 **Menu Bar（選單列）**，支援外接雙螢幕同步全螢幕顯示。

## 一鍵建置（產生 AwayScreen.app）

1. 解壓縮後，對 **`build_mac.command`** 點兩下執行（若提示安全性限制，請對它按右鍵 →「打開」）。
2. 若 Mac 尚未安裝命令列工具，系統會自動跳出安裝視窗，裝完後再點一次 `build_mac.command` 即可。
3. 建置完成後會在同資料夾產生 **`AwayScreen.app`**（帶有專屬馬桶圖示）。

## 日常使用與固定到 Dock

- 直接將 **`AwayScreen.app`** 拖進 **「應用程式（Applications）」**，再拖到下方 **Dock** 固定即可，之後不再需要 `build_mac.command`。
- 點擊 Dock 圖示即可開啟快速選單（或於設定開啟「一鍵暫離模式」後直接進入全螢幕）；右上角選單列（`🚻 暫離`）也可隨時切換狀態、進入詳細設定或結束程式。
