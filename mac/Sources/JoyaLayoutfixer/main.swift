import AppKit
import Carbon
import CJoya
import ServiceManagement
import UniformTypeIdentifiers

private let hebrewUI = Locale.preferredLanguages.first?.hasPrefix("he") ?? false
private func text(_ hebrew: String, _ english: String) -> String { hebrewUI ? hebrew : english }

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private let item = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
    private var engine: Engine!
    private var timer: Timer?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let me = NSRunningApplication.current
        if NSRunningApplication.runningApplications(withBundleIdentifier: me.bundleIdentifier ?? "").contains(where: { $0 != me }) { exit(0) }

        let folder = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Joya-layoutfixer")
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        guard joya_start(folder.appendingPathComponent("settings.json").path) != 0 else {
            show(text("Joya-layoutfixer לא הצליחה לטעון את רשימות המילים.", "Joya-layoutfixer could not load its word lists."))
            return NSApp.terminate(nil)
        }
        engine = Engine(sources: InputSources())
        item.button?.title = "Aא"
        item.menu = NSMenu()
        item.menu?.delegate = self

        if !AXIsProcessTrusted() { askForPermission() }
        // The permission can be given or taken away at any moment, and nothing announces it.
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.checkPermission() }
        checkPermission()
    }

    func applicationWillTerminate(_ notification: Notification) {
        engine?.stop()
        joya_flush()
    }

    private func checkPermission() {
        if AXIsProcessTrusted() { _ = engine.start() } else if engine.isListening { engine.stop() }
        item.button?.appearsDisabled = !working
    }

    private var working: Bool { engine.isListening && engine.sources.ready && joya_enabled() != 0 && !engine.isPaused }

    private func askForPermission() {
        AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
    }

    private func show(_ message: String) {
        let alert = NSAlert()
        alert.messageText = "Joya-layoutfixer"
        alert.informativeText = message
        alert.runModal()
    }

    // MARK: - Menu, built each time it opens

    private var status: String {
        if !engine.isListening { return text("צריך לאשר גישה (נגישות)", "Needs the Accessibility permission") }
        if !engine.sources.ready { return text("הוסיפו מקלדת עברית ומקלדת אנגלית", "Add a Hebrew and an English keyboard") }
        if let until = engine.pausedUntil, engine.isPaused {
            let time = until.formatted(date: .omitted, time: .shortened)
            return text("בהפסקה עד \(time)", "Paused until \(time)")
        }
        if joya_enabled() == 0 { return text("התיקון האוטומטי כבוי", "Automatic fixing is off") }
        if IsSecureEventInputEnabled() { return text("מושהה: שדה סיסמה או קלט מאובטח", "Waiting: a password field or secure input is active") }
        return text("פועלת. תיקונים מאז ההפעלה: \(joya_fix_count())", "Working. Fixes since it started: \(joya_fix_count())")
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        menu.addItem(withTitle: status, action: nil, keyEquivalent: "")
        if !engine.isListening { add(menu, text("פתיחת הגדרות ההרשאה…", "Open the permission settings…"), #selector(openPermissions)) }
        menu.addItem(.separator())
        add(menu, text("תיקון אוטומטי", "Fix automatically"), #selector(toggleEnabled), checked: joya_enabled() != 0)
        add(menu, engine.isPaused ? text("להמשיך עכשיו", "Resume now") : text("הפסקה לשעה", "Pause for an hour"), #selector(togglePause))
        addAppMenu(menu)
        addRecent(menu)
        add(menu, text("לימוד מילים מקובץ טקסט…", "Learn words from a text file…"), #selector(learnFromFile))
        if joya_my_words() > 0 {
            add(menu, text("לשכוח \(joya_my_words()) מילים שנלמדו מטקסט", "Forget \(joya_my_words()) words learned from a text"), #selector(forgetMyWords))
        }
        menu.addItem(.separator())
        add(menu, text("הפעלה עם כניסה למחשב", "Open at login"), #selector(toggleLogin), checked: SMAppService.mainApp.status == .enabled)
        add(menu, text("אתר הפרויקט", "Project page"), #selector(openSite))
        add(menu, text("יציאה", "Quit"), #selector(NSApplication.terminate(_:)), target: NSApp)
    }

    private func addAppMenu(_ menu: NSMenu) {
        guard !engine.appId.isEmpty else { return }
        let modes = NSMenu()
        for (mode, title) in [(JOYA_APP_NORMAL, text("רגיל", "Normal")), (JOYA_APP_CAREFUL, text("זהיר (טרמינל ועורכי קוד)", "Careful (terminals and code editors)")),
                              (JOYA_APP_OFF, text("כבוי", "Off"))] {
            add(modes, title, #selector(setMode(_:)), checked: engine.appMode == mode).tag = Int(mode)
        }
        menu.addItem(withTitle: text("ב-\(engine.appName)", "In \(engine.appName)"), action: nil, keyEquivalent: "").submenu = modes
    }

    private func addRecent(_ menu: NSMenu) {
        let recent = NSMenu()
        for index in 0..<10 {
            var buffer = [UInt16](repeating: 0, count: 160)
            let length = Int(joya_recent(Int32(index), &buffer, 160))
            if length == 0 { break }
            recent.addItem(withTitle: String(decoding: buffer.prefix(length), as: UTF16.self), action: nil, keyEquivalent: "")
        }
        guard recent.numberOfItems > 0 else { return }
        menu.addItem(withTitle: text("תיקונים אחרונים", "Recent fixes"), action: nil, keyEquivalent: "").submenu = recent
    }

    @discardableResult
    private func add(_ menu: NSMenu, _ title: String, _ action: Selector, checked: Bool = false, target: AnyObject? = nil) -> NSMenuItem {
        let item = menu.addItem(withTitle: title, action: action, keyEquivalent: "")
        item.target = target ?? self
        item.state = checked ? .on : .off
        return item
    }

    @objc private func toggleEnabled() { joya_set_enabled(joya_enabled() == 0 ? 1 : 0) }
    @objc private func togglePause() { engine.pausedUntil = engine.isPaused ? nil : Date().addingTimeInterval(3600) }
    @objc private func setMode(_ sender: NSMenuItem) { engine.setMode(Int32(sender.tag), for: engine.appId) }
    @objc private func openSite() { NSWorkspace.shared.open(URL(string: "https://github.com/sassongal/joya-layoutfixer")!) }

    /// Names and terms that repeat in a text the user wrote. The text itself is not kept.
    @objc private func learnFromFile() {
        NSApp.activate(ignoringOtherApps: true)
        let panel = NSOpenPanel()
        panel.allowedContentTypes = [.plainText]
        panel.message = text("בחרו טקסט שכתבתם, למשל ייצוא של שיחת וואטסאפ. שמות ומונחים שחוזרים בו יתוקנו מעכשיו לבד.",
                             "Pick a text you wrote, such as an exported WhatsApp chat. Names and terms that repeat in it are fixed from now on.")
        guard panel.runModal() == .OK, let url = panel.url else { return }
        DispatchQueue.global(qos: .userInitiated).async { // not in the way of the keyboard
            var encoding = String.Encoding.utf8
            guard let contents = try? String(contentsOf: url, usedEncoding: &encoding), contents.utf16.count < 20_000_000 else {
                return DispatchQueue.main.async { self.show(text("לא הצלחתי לקרוא את הקובץ.", "The file could not be read.")) }
            }
            let units = Array(contents.utf16)
            let learned = joya_learn(units, Int32(units.count))
            DispatchQueue.main.async {
                self.show(learned == 0 ? text("לא נמצאו מילים חדשות שחוזרות בטקסט.", "No new words that repeat in this text.")
                    : text("נלמדו \(learned) מילים חדשות.", "Learned \(learned) new words."))
            }
        }
    }

    @objc private func forgetMyWords() { joya_forget_my_words() }

    @objc private func openPermissions() {
        askForPermission()
        NSWorkspace.shared.open(URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")!)
    }

    @objc private func toggleLogin() {
        do {
            if SMAppService.mainApp.status == .enabled { try SMAppService.mainApp.unregister() } else { try SMAppService.mainApp.register() }
        } catch {
            show(error.localizedDescription)
        }
    }
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
