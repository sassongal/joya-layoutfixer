// The same check inside real programs: Terminal, Safari and Chrome, and in them the editors that real sites use (tests/editors.html).
import AppKit
import Carbon

final class OtherApps {
    private let english: TISInputSource, hebrew: TISInputSource
    private let press: (CGKeyCode, UInt32) -> Void
    private let folder = FileManager.default.temporaryDirectory.appendingPathComponent("joya-live")
    private let report: (_ name: String, _ ok: Bool?, _ detail: String) -> Void // ok nil: could not be tried

    init(english: TISInputSource, hebrew: TISInputSource, press: @escaping (CGKeyCode, UInt32) -> Void,
         report: @escaping (String, Bool?, String) -> Void) {
        (self.english, self.hebrew, self.press, self.report) = (english, hebrew, press, report)
    }

    func run() {
        try! FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        DispatchQueue.main.sync { NSApp.hide(nil) } // or our own window keeps the focus
        terminal()
        browser("Safari", "com.apple.Safari", [])
        browser("Google Chrome", "com.google.Chrome", ["--no-first-run", "--no-default-browser-check", "--user-data-dir=\(folder.path)/chrome"])
    }

    private func terminal() {
        let output = folder.appendingPathComponent("typed.txt"), script = folder.appendingPathComponent("read.command")
        // Reads four lines, then a hidden one, as a password prompt does.
        try! """
        #!/bin/bash
        for i in 1 2 3 4; do read -r line; echo "$line" >> '\(output.path)'; done
        read -rs -p 'password: ' line; echo "$line" >> '\(output.path)'
        """.write(to: script, atomically: true, encoding: .utf8)
        try! FileManager.default.setAttributes([.posixPermissions: 0o755], ofItemAtPath: script.path)
        open("Terminal", [script.path], [])
        guard bringToFront("com.apple.Terminal") else { return report("Terminal", nil, "its window did not come to the front") }
        Thread.sleep(forTimeInterval: 4)

        let lines: [(String, String, Bool, String)] = [
            ("Hebrew after a command", "git status akuo nv akunl ", false, "git status שלום מה שלומך"),
            ("commands on the Hebrew layout", "git status ", true, "git status"),
            ("plain commands", "npm run build cd src argv ", false, "npm run build cd src argv"),
            ("nothing changes on Return", "akuo", false, "akuo"),
            ("a hidden passphrase", "akuo nv akunl", false, "akuo nv akunl"),
        ]
        for (_, keys, startHebrew, _) in lines { type(keys + "\n", startHebrew) }
        let typed = ((try? String(contentsOf: output, encoding: .utf8)) ?? "").components(separatedBy: "\n")
        for (index, line) in lines.enumerated() { check("Terminal: \(line.0)", index < typed.count ? typed[index] : "(nothing)", line.3) }
    }

    private let sentences = [("Hebrew sentence", "akuo nv akunl ", false, "שלום מה שלומך"),
                             ("English sentence", "the meeting is tomorrow ", true, "the meeting is tomorrow"),
                             ("correct English", "this was typed correctly ", false, "this was typed correctly")]

    private func browser(_ app: String, _ id: String, _ arguments: [String]) {
        let marker = "\(id)|" // so that a page left open in another browser is not mistaken for this one
        let page = folder.appendingPathComponent("\(id).html")
        try! """
        <!doctype html><meta charset=utf-8><title>\(marker)</title>
        <textarea id=t autofocus></textarea><input id=p type=password autocomplete=off>
        <script>for (const e of [t, p]) e.oninput = () => document.title = '\(marker)' + e.value + '|'; t.focus()</script>
        """.write(to: page, atomically: true, encoding: .utf8)
        open(app, [page.path], arguments)
        for _ in 0..<60 where !title().contains(marker) {
            _ = bringToFront(id)
            Thread.sleep(forTimeInterval: 1)
        }
        guard title().contains(marker) else { return report(app, nil, "its window did not come to the front") }
        Thread.sleep(forTimeInterval: 2)

        for (name, keys, startHebrew, expected) in sentences {
            type(keys, startHebrew)
            check("\(app): \(name)", typed(), expected)
            for _ in 0..<40 { press(51, 6) } // empty the field
        }
        press(48, 40) // Tab, to the password field
        type("akuo nv akunl ", false)
        check("\(app): a password field is left alone", typed(), "akuo nv akunl")

        guard CommandLine.arguments.count > 2, let editors = try? String(contentsOfFile: CommandLine.arguments[2], encoding: .utf8) else { return }
        for kind in ["plain", "lexical", "prosemirror", "quill", "hidden"] {
            let marker = "\(id)-\(kind)", page = folder.appendingPathComponent("\(marker).html")
            try! editors.replacingOccurrences(of: "KIND", with: kind).replacingOccurrences(of: "MARKER", with: marker).write(to: page, atomically: true, encoding: .utf8)
            open(app, [page.path], [])
            for _ in 0..<20 where !title().contains(marker) { Thread.sleep(forTimeInterval: 1) }
            guard title().contains(marker) else { report("\(app), \(kind) editor", nil, "the page did not load"); continue }
            Thread.sleep(forTimeInterval: 1.5)
            for (name, keys, startHebrew, expected) in sentences {
                type(keys, startHebrew)
                check("\(app), \(kind) editor: \(name)", typed(), expected)
                for _ in 0..<40 { press(51, 6) }
            }
        }
    }

    private func typed() -> String {
        let parts = title().components(separatedBy: "|")
        return parts.count > 1 ? parts[1] : title()
    }

    private func check(_ name: String, _ got: String, _ expected: String) {
        let text = got.trimmingCharacters(in: .whitespaces)
        report(name, text == expected, "got \(text.debugDescription), expected \(expected.debugDescription)")
    }

    private func type(_ keys: String, _ startHebrew: Bool) {
        DispatchQueue.main.sync { _ = TISSelectInputSource(startHebrew ? hebrew : english) }
        Thread.sleep(forTimeInterval: 0.8)
        for key in keys { press(letters[key]!, 40) }
        Thread.sleep(forTimeInterval: 1)
    }

    private func open(_ app: String, _ files: [String], _ arguments: [String]) {
        let process = Process()
        process.executableURL = URL(fileURLWithPath: "/usr/bin/open")
        process.arguments = ["-a", app] + files + (arguments.isEmpty ? [] : ["--args"] + arguments)
        try? process.run()
        process.waitUntilExit()
    }

    private func bringToFront(_ id: String) -> Bool {
        for _ in 0..<40 {
            let isFront = DispatchQueue.main.sync {
                if NSWorkspace.shared.frontmostApplication?.bundleIdentifier == id { return true }
                NSWorkspace.shared.frontmostApplication?.hide() // or macOS may keep it in front
                NSRunningApplication.runningApplications(withBundleIdentifier: id).first?.activate()
                return false
            }
            if isFront { return true }
            Thread.sleep(forTimeInterval: 0.5)
        }
        return false
    }

    /// The title of the window in front.
    private func title() -> String {
        guard let pid = DispatchQueue.main.sync(execute: { NSWorkspace.shared.frontmostApplication?.processIdentifier }) else { return "" }
        let app = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(app, 0.5)
        var window: CFTypeRef?, title: CFTypeRef?
        guard AXUIElementCopyAttributeValue(app, kAXFocusedWindowAttribute as CFString, &window) == .success, let window,
              AXUIElementCopyAttributeValue(window as! AXUIElement, kAXTitleAttribute as CFString, &title) == .success else { return "" }
        return title as? String ?? ""
    }
}
