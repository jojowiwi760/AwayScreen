import Cocoa
import WebKit
import IOKit.pwr_mgt

struct StatusItem: Codable {
    var id: String
    var icon: String
    var svgKey: String
    var badge: String
    var main: String
    var sub: String
    var theme: String
    var countdownMinutes: Int
    var bgMedia: String?
    var bgMediaType: String?
    var enabled: Bool
}

struct AppSettings: Codable {
    var oneClickMode: Bool
    var defaultStatusId: String
    var hotkey: String
    var showTimer: Bool
    var multiMonitor: Bool
    var drift: Bool
    var exitOnClick: Bool
    var autoStart: Bool
    var statuses: [StatusItem]
}

class AwayWindow: NSWindow {
    override var canBecomeKey: Bool { return true }
    override var canBecomeMain: Bool { return true }
}

class AppDelegate: NSObject, NSApplicationDelegate, WKScriptMessageHandler {
    private var statusItem: NSStatusItem!
    private var settings: AppSettings!
    private var dataDir: URL!
    private var mediaDir: URL!
    private var uiDir: URL!
    private var settingsURL: URL!

    private var quickMenuWin: NSWindow?
    private var quickMenuWeb: WKWebView?
    private var settingsWin: NSWindow?
    private var settingsWeb: WKWebView?
    private var awayWins: [NSWindow] = []
    private var awayWebs: [WKWebView] = []
    private var activeAwayState: [String: Any]?
    private var pendingEditStatusId: String?
    private var sleepAssertionID: IOPMAssertionID = 0
    private var hasSleepAssertion = false

    func applicationDidFinishLaunching(_ notification: Notification) {
        let appSupport = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first!
        dataDir = appSupport.appendingPathComponent("AwayScreen", isDirectory: true)
        mediaDir = dataDir.appendingPathComponent("media", isDirectory: true)
        uiDir = dataDir.appendingPathComponent("ui", isDirectory: true)
        try? FileManager.default.createDirectory(at: dataDir, withIntermediateDirectories: true)
        try? FileManager.default.createDirectory(at: mediaDir, withIntermediateDirectories: true)
        try? FileManager.default.createDirectory(at: uiDir, withIntermediateDirectories: true)
        for uiName in ["away", "quickmenu", "settings"] {
            if let src = Bundle.main.url(forResource: uiName, withExtension: "html", subdirectory: "ui") {
                let dst = uiDir.appendingPathComponent("\(uiName).html")
                try? FileManager.default.removeItem(at: dst)
                try? FileManager.default.copyItem(at: src, to: dst)
            }
        }
        settingsURL = dataDir.appendingPathComponent("settings.json")

        settings = loadSettings()
        setupStatusBar()
        onActivateRequested()
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        onActivateRequested()
        return true
    }

    private func defaultSettings() -> AppSettings {
        return AppSettings(
            oneClickMode: false,
            defaultStatusId: "restroom",
            hotkey: "None",
            showTimer: false,
            multiMonitor: true,
            drift: true,
            exitOnClick: true,
            autoStart: false,
            statuses: [
                StatusItem(id: "restroom", icon: "🚻", svgKey: "restroom", badge: "暫離中", main: "上廁所", sub: "馬上回來，有事請稍候或傳訊息給我", theme: "yellow", countdownMinutes: 5, enabled: true),
                StatusItem(id: "meal", icon: "🍱", svgKey: "", badge: "用餐中", main: "去吃飯", sub: "用餐後返回工位，急事請傳訊息", theme: "yellow", countdownMinutes: 60, enabled: true),
                StatusItem(id: "pantry", icon: "☕", svgKey: "cup", badge: "暫離中", main: "茶水間", sub: "裝水／泡咖啡，馬上回來", theme: "green", countdownMinutes: 5, enabled: true),
                StatusItem(id: "meeting", icon: "📋", svgKey: "phone", badge: "會議中", main: "開會中", sub: "正在開會，結束後立即回覆訊息", theme: "blue", countdownMinutes: 30, enabled: true),
                StatusItem(id: "discuss", icon: "💬", svgKey: "", badge: "暫離中", main: "討論事情", sub: "在同事座位／會議區討論，馬上回來", theme: "blue", countdownMinutes: 15, enabled: true),
                StatusItem(id: "away", icon: "🚶", svgKey: "", badge: "暫離中", main: "暫時離開", sub: "馬上回來，有事請稍候或傳訊息給我", theme: "yellow", countdownMinutes: 0, enabled: true),
                StatusItem(id: "offwork", icon: "🏠", svgKey: "", badge: "已結束工作", main: "已下班", sub: "今日工作已結束，有事請明天再聯絡", theme: "light", countdownMinutes: 0, enabled: true),
                StatusItem(id: "water", icon: "🥤", svgKey: "cup", badge: "暫離中", main: "裝水 / 咖啡", sub: "喝口水馬上回工位", theme: "yellow", countdownMinutes: 5, enabled: false),
                StatusItem(id: "phone", icon: "📞", svgKey: "phone", badge: "通話中", main: "講電話 / 開會", sub: "暫時離開座位，急事請傳訊息", theme: "blue", countdownMinutes: 15, enabled: false)
            ]
        )
    }

    private func loadSettings() -> AppSettings {
        if let data = try? Data(contentsOf: settingsURL),
           let decoded = try? JSONDecoder().decode(AppSettings.self, from: data),
           !decoded.statuses.isEmpty {
            return decoded
        }
        let def = defaultSettings()
        saveSettings(def)
        return def
    }

    private func saveSettings(_ s: AppSettings) {
        if let data = try? JSONEncoder().encode(s) {
            try? data.write(to: settingsURL)
        }
    }

    private func setupStatusBar() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        if let btn = statusItem.button {
            btn.title = "🚻 暫離"
        }
        rebuildStatusMenu()
    }

    private func rebuildStatusMenu() {
        let menu = NSMenu()
        for item in settings.statuses where item.enabled {
            let mi = NSMenuItem(title: "\(item.icon) \(item.main)", action: #selector(menuStatusClicked(_:)), keyEquivalent: "")
            mi.representedObject = item.id
            mi.target = self
            menu.addItem(mi)
        }
        menu.addItem(NSMenuItem.separator())
        let openQuick = NSMenuItem(title: "開啟快速選單", action: #selector(menuOpenQuick), keyEquivalent: "")
        openQuick.target = self
        menu.addItem(openQuick)

        let openSet = NSMenuItem(title: "詳細設定...", action: #selector(menuOpenSettings), keyEquivalent: ",")
        openSet.target = self
        menu.addItem(openSet)

        menu.addItem(NSMenuItem.separator())
        let quit = NSMenuItem(title: "結束程式", action: #selector(menuQuit), keyEquivalent: "q")
        quit.target = self
        menu.addItem(quit)

        statusItem.menu = menu
    }

    @objc private func menuStatusClicked(_ sender: NSMenuItem) {
        if let sid = sender.representedObject as? String {
            startAwayById(sid)
        }
    }

    @objc private func menuOpenQuick() { showQuickMenu() }
    @objc private func menuOpenSettings() { showSettingsWindow(nil) }
    @objc private func menuQuit() {
        exitAwayMode()
        NSApplication.shared.terminate(nil)
    }

    private func onActivateRequested() {
        if !awayWins.isEmpty {
            exitAwayMode()
            return
        }
        if settings.oneClickMode {
            startAwayById(settings.defaultStatusId)
        } else {
            showQuickMenu()
        }
    }

    private func makeWebView(frame: NSRect) -> WKWebView {
        let config = WKWebViewConfiguration()
        config.userContentController.add(self, name: "awayBridge")
        let wv = WKWebView(frame: frame, configuration: config)
        wv.setValue(false, forKey: "drawsBackground")
        return wv
    }

    private func loadUI(_ webView: WKWebView, name: String) {
        let url = uiDir.appendingPathComponent("\(name).html")
        if FileManager.default.fileExists(atPath: url.path) {
            webView.loadFileURL(url, allowingReadAccessTo: dataDir)
        } else if let bUrl = Bundle.main.url(forResource: name, withExtension: "html", subdirectory: "ui") {
            webView.loadFileURL(bUrl, allowingReadAccessTo: bUrl.deletingLastPathComponent())
        }
    }

    private func sendToWeb(_ webView: WKWebView?, object: Any) {
        guard let wv = webView,
              let data = try? JSONSerialization.data(withJSONObject: object, options: []),
              let jsonStr = String(data: data, encoding: .utf8) else { return }
        DispatchQueue.main.async {
            wv.evaluateJavaScript("window.__onNativeMessage && window.__onNativeMessage(\(jsonStr));", completionHandler: nil)
        }
    }

    private func settingsAsDict() -> Any {
        guard let data = try? JSONEncoder().encode(settings),
              let obj = try? JSONSerialization.jsonObject(with: data, options: []) else { return [:] }
        return obj
    }

    private func showQuickMenu() {
        if let win = quickMenuWin {
            positionQuickMenu(win)
            win.makeKeyAndOrderFront(nil)
            NSApplication.shared.activate(ignoringOtherApps: true)
            sendToWeb(quickMenuWeb, object: ["type": "SYNC_SETTINGS", "payload": settingsAsDict()])
            return
        }

        let rect = NSRect(x: 0, y: 0, width: 380, height: 450)
        let win = AwayWindow(contentRect: rect, styleMask: [.borderless], backing: .buffered, defer: false)
        win.isOpaque = false
        win.backgroundColor = .clear
        win.level = .floating
        win.hasShadow = true

        let wv = makeWebView(frame: rect)
        win.contentView = wv
        quickMenuWin = win
        quickMenuWeb = wv
        positionQuickMenu(win)
        win.makeKeyAndOrderFront(nil)
        NSApplication.shared.activate(ignoringOtherApps: true)
        loadUI(wv, name: "quickmenu")
    }

    private func positionQuickMenu(_ win: NSWindow) {
        if let scr = NSScreen.main {
            let vf = scr.visibleFrame
            let x = vf.midX - win.frame.width / 2
            let y = vf.midY - win.frame.height / 2
            win.setFrameOrigin(NSPoint(x: x, y: y))
        }
    }

    private func showSettingsWindow(_ editStatusId: String?) {
        pendingEditStatusId = editStatusId
        if let win = settingsWin {
            win.makeKeyAndOrderFront(nil)
            NSApplication.shared.activate(ignoringOtherApps: true)
            var payload: [String: Any] = ["type": "SYNC_SETTINGS", "payload": settingsAsDict()]
            if let eid = pendingEditStatusId { payload["editStatusId"] = eid }
            sendToWeb(settingsWeb, object: payload)
            pendingEditStatusId = nil
            return
        }

        let rect = NSRect(x: 0, y: 0, width: 900, height: 660)
        let win = NSWindow(contentRect: rect, styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        win.title = "暫離螢幕保護程式｜詳細設定"
        win.center()
        win.isReleasedWhenClosed = false
        win.backgroundColor = NSColor(calibratedRed: 0.06, green: 0.07, blue: 0.08, alpha: 1)

        let wv = makeWebView(frame: rect)
        wv.autoresizingMask = [.width, .height]
        win.contentView = wv
        settingsWin = win
        settingsWeb = wv
        win.makeKeyAndOrderFront(nil)
        NSApplication.shared.activate(ignoringOtherApps: true)
        loadUI(wv, name: "settings")
    }

    private func startAwayById(_ id: String) {
        let item = settings.statuses.first(where: { $0.id == id }) ?? settings.statuses.first!
        launchAwayScreens(item)
    }

    private func launchAwayScreens(_ item: StatusItem) {
        exitAwayMode()
        quickMenuWin?.orderOut(nil)

        let reason = "AwayScreen Active" as CFString
        let res = IOPMAssertionCreateWithName(kIOPMAssertionTypeNoDisplaySleep as CFString, IOPMAssertionLevel(kIOPMAssertionLevelOn), reason, &sleepAssertionID)
        hasSleepAssertion = (res == kIOReturnSuccess)

        let nowMs = Int64(Date().timeIntervalSince1970 * 1000)
        let statusesJson = (try? JSONSerialization.jsonObject(with: JSONEncoder().encode(settings.statuses), options: [])) ?? []

        activeAwayState = [
            "id": item.id,
            "badge": item.badge,
            "main": item.main,
            "sub": item.sub,
            "icon": item.icon,
            "svgKey": item.svgKey,
            "theme": item.theme.isEmpty ? "yellow" : item.theme,
            "drift": settings.drift,
            "exitOnClick": settings.exitOnClick,
            "showTimer": settings.showTimer,
            "countdownMinutes": item.countdownMinutes,
            "bgMedia": item.bgMedia ?? "",
            "bgMediaType": item.bgMediaType ?? "",
            "mediaBaseUrl": "../media/",
            "startTime": nowMs,
            "statuses": statusesJson
        ]

        let targetScreens = settings.multiMonitor ? NSScreen.screens : (NSScreen.main.map { [$0] } ?? [])
        for scr in targetScreens {
            let win = AwayWindow(contentRect: scr.frame, styleMask: [.borderless], backing: .buffered, defer: false)
            win.setFrame(scr.frame, display: true)
            win.level = .screenSaver
            win.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
            win.backgroundColor = NSColor(calibratedRed: 0.06, green: 0.07, blue: 0.08, alpha: 1)

            let wv = makeWebView(frame: NSRect(origin: .zero, size: scr.frame.size))
            wv.autoresizingMask = [.width, .height]
            win.contentView = wv

            awayWins.append(win)
            awayWebs.append(wv)
            win.makeKeyAndOrderFront(nil)
            loadUI(wv, name: "away")
        }
        NSApplication.shared.activate(ignoringOtherApps: true)
    }

    private func exitAwayMode() {
        if hasSleepAssertion {
            IOPMAssertionRelease(sleepAssertionID)
            hasSleepAssertion = false
        }
        for w in awayWins {
            w.orderOut(nil)
            w.close()
        }
        awayWins.removeAll()
        awayWebs.removeAll()
        activeAwayState = nil
    }

    private func applyAutoStart(_ enable: Bool) {
        let agentsDir = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/LaunchAgents")
        let plistURL = agentsDir.appendingPathComponent("com.awayscreen.app.plist")
        if !enable {
            try? FileManager.default.removeItem(at: plistURL)
            return
        }
        try? FileManager.default.createDirectory(at: agentsDir, withIntermediateDirectories: true)
        let exePath = Bundle.main.executablePath ?? ""
        let plist = """
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0">
        <dict>
          <key>Label</key><string>com.awayscreen.app</string>
          <key>ProgramArguments</key><array><string>\(exePath)</string></array>
          <key>RunAtLoad</key><true/>
        </dict>
        </plist>
        """
        try? plist.write(to: plistURL, atomically: true, encoding: .utf8)
    }

    func userContentController(_ userContentController: WKUserContentController, didReceive message: WKScriptMessage) {
        guard let msg = message.body as? [String: Any],
              let type = msg["type"] as? String else { return }

        switch type {
        case "MENU_READY":
            sendToWeb(quickMenuWeb, object: ["type": "SYNC_SETTINGS", "payload": settingsAsDict()])
        case "HIDE_MENU":
            quickMenuWin?.orderOut(nil)
        case "OPEN_SETTINGS":
            quickMenuWin?.orderOut(nil)
            exitAwayMode()
            let eid = msg["editStatusId"] as? String
            showSettingsWindow(eid)
        case "SET_ONE_CLICK":
            let sid = (msg["statusId"] as? String) ?? settings.defaultStatusId
            let enable = (msg["enable"] as? Bool) ?? true
            settings.oneClickMode = enable
            if enable { settings.defaultStatusId = sid }
            saveSettings(settings)
            rebuildStatusMenu()
            sendToWeb(quickMenuWeb, object: ["type": "SYNC_SETTINGS", "payload": settingsAsDict()])
        case "DELETE_STATUS":
            if let sid = msg["statusId"] as? String, settings.statuses.count > 1 {
                settings.statuses.removeAll { $0.id == sid }
                if settings.defaultStatusId == sid, let first = settings.statuses.first {
                    settings.defaultStatusId = first.id
                }
                saveSettings(settings)
                rebuildStatusMenu()
                sendToWeb(quickMenuWeb, object: ["type": "SYNC_SETTINGS", "payload": settingsAsDict()])
            }
        case "REORDER_STATUSES":
            if let order = msg["order"] as? [String] {
                var reordered: [StatusItem] = []
                for id in order {
                    if let found = settings.statuses.first(where: { $0.id == id }) {
                        reordered.append(found)
                    }
                }
                for item in settings.statuses where !reordered.contains(where: { $0.id == item.id }) {
                    reordered.append(item)
                }
                settings.statuses = reordered
                saveSettings(settings)
                rebuildStatusMenu()
            }
        case "START_AWAY":
            let sid = (msg["statusId"] as? String) ?? settings.defaultStatusId
            startAwayById(sid)
        case "START_CUSTOM_AWAY":
            let p = msg["payload"] as? [String: Any]
            let custom = StatusItem(
                id: "custom",
                icon: "✏️",
                svgKey: "",
                badge: (p?["badge"] as? String) ?? "暫離中",
                main: (p?["main"] as? String) ?? "暫時離開",
                sub: (p?["sub"] as? String) ?? "馬上回來",
                theme: "yellow",
                countdownMinutes: (p?["countdownMinutes"] as? Int) ?? 0,
                enabled: true
            )
            launchAwayScreens(custom)
        case "AWAY_READY":
            if let st = activeAwayState {
                for wv in awayWebs { sendToWeb(wv, object: ["type": "SYNC_STATE", "payload": st]) }
            }
        case "UPDATE_AWAY":
            if var p = msg["payload"] as? [String: Any] {
                if let st = p["showTimer"] as? Bool {
                    settings.showTimer = st
                    saveSettings(settings)
                }
                let statusesJson = (try? JSONSerialization.jsonObject(with: JSONEncoder().encode(settings.statuses), options: [])) ?? []
                p["statuses"] = statusesJson
                p["mediaBaseUrl"] = "../media/"
                activeAwayState = p
                for wv in awayWebs { sendToWeb(wv, object: ["type": "SYNC_STATE", "payload": p]) }
            }
        case "EXIT_AWAY":
            exitAwayMode()
        case "SETTINGS_READY":
            var payload: [String: Any] = ["type": "SYNC_SETTINGS", "payload": settingsAsDict()]
            if let eid = pendingEditStatusId { payload["editStatusId"] = eid }
            sendToWeb(settingsWeb, object: payload)
            pendingEditStatusId = nil
        case "PICK_BACKGROUND":
            let panel = NSOpenPanel()
            panel.canChooseFiles = true
            panel.canChooseDirectories = false
            panel.allowsMultipleSelection = false
            panel.begin { resp in
                if resp == .OK, let url = panel.url {
                    let ext = url.pathExtension.lowercased()
                    let isVideo = ["mp4", "webm", "mov", "m4v", "ogv"].contains(ext)
                    let mediaType = isVideo ? "video" : "image"
                    let safeName = "bg_\(Int(Date().timeIntervalSince1970 * 1000)).\(ext)"
                    let dest = self.mediaDir.appendingPathComponent(safeName)
                    try? FileManager.default.copyItem(at: url, to: dest)
                    self.sendToWeb(self.settingsWeb, object: [
                        "type": "BACKGROUND_PICKED",
                        "fileName": safeName,
                        "mediaType": mediaType
                    ])
                }
            }
        case "SAVE_SETTINGS":
            if let payload = msg["payload"],
               let data = try? JSONSerialization.data(withJSONObject: payload, options: []),
               let updated = try? JSONDecoder().decode(AppSettings.self, from: data),
               !updated.statuses.isEmpty {
                settings = updated
                saveSettings(settings)
                applyAutoStart(settings.autoStart)
                rebuildStatusMenu()
                sendToWeb(quickMenuWeb, object: ["type": "SYNC_SETTINGS", "payload": settingsAsDict()])
            }
            if let launchAfter = msg["launchAfter"] as? Bool, launchAfter {
                settingsWin?.orderOut(nil)
                startAwayById(settings.defaultStatusId)
            }
        case "CREATE_SHORTCUT":
            sendToWeb(settingsWeb, object: ["type": "TOAST", "text": "macOS 請直接將 AwayScreen.app 拖進「應用程式」或下方 Dock 即可固定使用"])
        case "OPEN_DATA_DIR":
            NSWorkspace.shared.open(dataDir)
        default:
            break
        }
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.setActivationPolicy(.regular)
app.delegate = delegate
app.run()
