// Presses real keys into a real window while Joya-layoutfixer runs, and compares what appears. Usage: LiveTyping <report file>
import AppKit
import Carbon
import IOKit
import IOKit.hidsystem

struct Check { let name: String, startHebrew: Bool, keys: String, expected: String, secure: Bool, gapMs: UInt32; var selected = "", caps = false, completes = false }

let letters: [Character: CGKeyCode] = Dictionary(uniqueKeysWithValues: zip("abcdefghijklmnopqrstuvwxyz,./;' \n\u{8}",
    [0, 11, 8, 2, 14, 3, 5, 4, 34, 38, 40, 37, 46, 45, 31, 35, 12, 15, 1, 17, 32, 9, 13, 7, 16, 6, 43, 47, 44, 41, 39, 49, 36, 51]))
let doubleShift: Character = "⇧"

let checks = [
    Check(name: "English layout, Hebrew meant", startHebrew: false, keys: "akuo ", expected: "שלום ", secure: false, gapMs: 40),
    Check(name: "the rest of the sentence follows", startHebrew: false, keys: "akuo nv akunl ", expected: "שלום מה שלומך ", secure: false, gapMs: 40),
    Check(name: "very fast typing", startHebrew: false, keys: "akuo nv akunl tbh rumv kvhcy ", expected: "שלום מה שלומך אני רוצה להיבט ", secure: false, gapMs: 8),
    Check(name: "Hebrew layout, English meant", startHebrew: true, keys: "hello world this is good ", expected: "hello world this is good ", secure: false, gapMs: 40),
    Check(name: "correct English stays", startHebrew: false, keys: "the quick brown fox ", expected: "the quick brown fox ", secure: false, gapMs: 25),
    Check(name: "correct Hebrew stays", startHebrew: true, keys: "akuo nv akunl ", expected: "שלום מה שלומך ", secure: false, gapMs: 25),
    Check(name: "Return fixes too", startHebrew: false, keys: "akuo\n", expected: "שלום\n", secure: false, gapMs: 40),
    Check(name: "Delete undoes", startHebrew: false, keys: "akuo \u{8}", expected: "akuo ", secure: false, gapMs: 60),
    Check(name: "two Shift taps convert", startHebrew: false, keys: "zzz⇧", expected: "זזז", secure: false, gapMs: 40),
    Check(name: "two Shift taps convert selected text", startHebrew: true, keys: "⇧", expected: "hello world", secure: false, gapMs: 40, selected: "יקךךם ׳םרךג"),
    Check(name: "Caps Lock left on, English layout", startHebrew: false, keys: "akuo nv akunl ", expected: "שלום מה שלומך ", secure: false, gapMs: 40, caps: true),
    Check(name: "Caps Lock left on, Hebrew layout", startHebrew: true, keys: "akuo nv akunl ", expected: "שלום מה שלומך ", secure: false, gapMs: 40, caps: true),
    Check(name: "a field that completes words, as an address bar", startHebrew: false, keys: "akuo ", expected: "שלום ", secure: false, gapMs: 40, completes: true),
    Check(name: "a password field is left alone", startHebrew: false, keys: "akuo nv ", expected: "akuo nv ", secure: true, gapMs: 40),
]

func layout(_ id: String) -> TISInputSource? {
    let all = TISCreateInputSourceList([kTISPropertyInputSourceID: id] as CFDictionary, true).takeRetainedValue() as! [TISInputSource]
    return all.first
}

final class Host: NSObject, NSApplicationDelegate, NSTextViewDelegate {
    var completes = false
    private var lengthBefore = 0

    func textDidChange(_ notification: Notification) {
        defer { lengthBefore = field.string.utf16.count }
        guard completes, field.string == "akuo", lengthBefore < 4 else { return } // nothing completes while deleting
        field.textStorage!.append(NSAttributedString(string: "zz"))
        field.setSelectedRange(NSRange(location: 4, length: 2))
    }

    let window = NSWindow(contentRect: NSRect(x: 200, y: 300, width: 600, height: 200), styleMask: [.titled], backing: .buffered, defer: false)
    let field = NSTextView(frame: NSRect(x: 0, y: 40, width: 600, height: 160))
    let password = NSSecureTextField(frame: NSRect(x: 0, y: 0, width: 600, height: 30))
    var report = ""

    func applicationDidFinishLaunching(_ notification: Notification) {
        field.delegate = self
        field.isAutomaticSpellingCorrectionEnabled = false
        field.isAutomaticTextCompletionEnabled = false
        field.isAutomaticQuoteSubstitutionEnabled = false
        field.isAutomaticTextReplacementEnabled = false
        window.contentView!.addSubview(field)
        window.contentView!.addSubview(password)
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps: true)
        Thread.detachNewThread { self.run() }
    }

    func run() {
        let english = layout("com.apple.keylayout.ABC") ?? layout("com.apple.keylayout.US")!
        let hebrew = layout("com.apple.keylayout.Hebrew")!
        DispatchQueue.main.sync {
            for source in [english, hebrew] { TISEnableInputSource(source) }
        }
        Thread.sleep(forTimeInterval: 2)
        say("can post events: \(CGPreflightPostEventAccess()), trusted: \(AXIsProcessTrusted()), active: \(DispatchQueue.main.sync { NSApp.isActive })")
        var failed = 0
        for check in checks {
            DispatchQueue.main.sync {
                NSApp.activate(ignoringOtherApps: true)
                TISSelectInputSource(check.startHebrew ? hebrew : english)
                completes = check.completes
                field.string = check.selected
                password.stringValue = ""
                window.makeFirstResponder(check.secure ? password : field)
            }
            Thread.sleep(forTimeInterval: 0.8)
            click() // a click starts a new word, as it does for a person
            if !check.selected.isEmpty { DispatchQueue.main.sync { field.selectAll(nil) } }
            if check.caps { setCapsLock(true) }
            for key in check.keys {
                if key == doubleShift { for _ in 0..<2 { shift() } } else { press(letters[key]!, check.gapMs) }
            }
            Thread.sleep(forTimeInterval: 0.8)
            let shown = DispatchQueue.main.sync { check.secure ? (password.currentEditor()?.string ?? password.stringValue) : field.string }
            let capsStuck = CGEventSource.flagsState(.combinedSessionState).contains(.maskAlphaShift)
            if capsStuck { setCapsLock(false) }
            let ok = shown == check.expected && !capsStuck
            if !ok { failed += 1 }
            say("\(ok ? "ok  " : "FAIL") \(check.name)\(ok ? "" : ": got \(shown.debugDescription), expected \(check.expected.debugDescription)\(capsStuck ? ", Caps Lock is still on" : "")")")
        }
        var total = checks.count
        OtherApps(english: english, hebrew: hebrew, press: press) { name, ok, detail in
            guard let ok else { return self.say("SKIP \(name): \(detail)") }
            total += 1
            if !ok { failed += 1 }
            self.say("\(ok ? "ok  " : "FAIL") \(name)\(ok ? "" : ": \(detail)")")
        }.run()
        say("\(total - failed) of \(total) passed")
        exit(failed == 0 ? 0 : 1)
    }

    func say(_ line: String) {
        report += line + "\n"
        try! report.write(toFile: CommandLine.arguments[1], atomically: true, encoding: .utf8)
    }

    func press(_ code: CGKeyCode, _ gapMs: UInt32) {
        for down in [true, false] {
            let event = CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: down)!
            if CGEventSource.flagsState(.combinedSessionState).contains(.maskAlphaShift) { event.flags.insert(.maskAlphaShift) }
            event.post(tap: .cghidEventTap)
            usleep(gapMs * 500)
        }
    }

    func setCapsLock(_ on: Bool) {
        let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching(kIOHIDSystemClass))
        var connection: io_connect_t = 0
        IOServiceOpen(service, mach_task_self_, UInt32(kIOHIDParamConnectType), &connection)
        IOHIDSetModifierLockState(connection, Int32(kIOHIDCapsLockState), on)
        IOServiceClose(connection)
        Thread.sleep(forTimeInterval: 0.4)
    }

    func shift() {
        for down in [true, false] {
            let event = CGEvent(keyboardEventSource: nil, virtualKey: 56, keyDown: down)!
            event.type = .flagsChanged
            event.flags = down ? .maskShift : []
            event.post(tap: .cghidEventTap)
            usleep(50_000)
        }
    }

    /// In the window's title bar, so the focused field keeps its focus.
    func click() {
        let screen = DispatchQueue.main.sync { NSScreen.screens[0].frame.height }
        let point = CGPoint(x: window.frame.midX, y: screen - window.frame.maxY + 10)
        for type in [CGEventType.leftMouseDown, .leftMouseUp] {
            CGEvent(mouseEventSource: nil, mouseType: type, mouseCursorPosition: point, mouseButton: .left)!.post(tap: .cghidEventTap)
            usleep(80_000)
        }
    }
}

let app = NSApplication.shared
let host = Host()
app.delegate = host
app.setActivationPolicy(.regular)
app.run()
