import AppKit
import Carbon
import CJoya

/// Listens to the keyboard and types the fixes.
///
/// Everything happens inside the event tap, on the main thread. A fix is posted at the tap's own place in the event stream
/// (`tapPostEvent`), so it reaches the app before the key that caused it and before anything typed later. That is why, unlike
/// on Windows, no keys have to be held back and replayed.
///
/// macOS itself keeps password fields out: while one has focus, "secure input" is on and the tap gets no keys.
final class Engine {
    /// After switching layouts the Mac may still print the next keys on the old one. For this long we say what they print.
    private static let layoutSettleMs: Int64 = 400
    private static let ownEvent: Int64 = 0x4A4F5941 // "JOYA"
    private static let deleteKey: CGKeyCode = 51

    let sources: InputSources
    private var tap: CFMachPort?
    private var runLoopSource: CFRunLoopSource?
    private var settleUntil: Int64 = 0
    private var capsOffUntil: Int64 = 0
    private(set) var appId = ""
    private(set) var appName = ""
    private(set) var appMode = JOYA_APP_NORMAL
    var pausedUntil: Date?

    init(sources: InputSources) {
        self.sources = sources
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] note in
            self?.appChanged(note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication)
        }
        appChanged(NSWorkspace.shared.frontmostApplication)
    }

    var isListening: Bool { tap.map { CGEvent.tapIsEnabled(tap: $0) } ?? false }
    var isPaused: Bool { (pausedUntil ?? .distantPast) > Date() }

    /// False when macOS refuses, which means the Accessibility permission is missing.
    func start() -> Bool {
        if isListening { return true }
        stop()
        let events: [CGEventType] = [.keyDown, .keyUp, .flagsChanged, .leftMouseDown, .rightMouseDown, .otherMouseDown]
        let mask = events.reduce(CGEventMask(0)) { $0 | (1 << $1.rawValue) }
        guard let port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .defaultTap, eventsOfInterest: mask,
                                           callback: { proxy, type, event, me in
                                               Unmanaged<Engine>.fromOpaque(me!).takeUnretainedValue().handle(proxy, type, event)
                                           }, userInfo: Unmanaged.passUnretained(self).toOpaque()) else { return false }
        tap = port
        runLoopSource = CFMachPortCreateRunLoopSource(nil, port, 0)
        CFRunLoopAddSource(CFRunLoopGetMain(), runLoopSource, .commonModes)
        CGEvent.tapEnable(tap: port, enable: true)
        return true
    }

    /// Also when the permission is taken away: a tap that stays behind without it can hold up the keyboard for the whole Mac.
    func stop() {
        if let runLoopSource { CFRunLoopRemoveSource(CFRunLoopGetMain(), runLoopSource, .commonModes) }
        if let tap { CFMachPortInvalidate(tap) }
        tap = nil
        runLoopSource = nil
        joya_reset()
    }

    func setMode(_ mode: Int32, for id: String) {
        joya_set_app_mode(id, mode)
        appMode = joya_set_app(appId)
    }

    private func appChanged(_ app: NSRunningApplication?) {
        guard let app, app.processIdentifier != ProcessInfo.processInfo.processIdentifier else { return }
        appId = app.bundleIdentifier ?? ""
        appName = app.localizedName ?? appId
        appMode = joya_set_app(appId)
    }

    // MARK: - Inside the tap: must stay fast

    private func handle(_ proxy: CGEventTapProxy, _ type: CGEventType, _ event: CGEvent) -> Unmanaged<CGEvent>? {
        let pass = Unmanaged.passUnretained(event)
        switch type {
        case .tapDisabledByTimeout, .tapDisabledByUserInput:
            if let tap { CGEvent.tapEnable(tap: tap, enable: true) }
            joya_reset()
            return pass
        case .keyDown, .keyUp, .flagsChanged:
            break
        default: // a click moves the caret
            joya_reset()
            return pass
        }
        if event.getIntegerValueField(.eventSourceUserData) == Self.ownEvent { return pass }
        guard !IsSecureEventInputEnabled(), let hebrew = sources.hebrewIsActive, sources.ready else {
            joya_reset()
            return pass
        }

        if self.now(event) < capsOffUntil { event.flags.remove(.maskAlphaShift) } // pressed before Caps Lock really went off
        let code = Int32(event.getIntegerValueField(.keyboardEventKeycode))
        let now = self.now(event)
        let modifiers = Self.modifiers(event.flags)
        let isDown = type == .keyDown || (type == .flagsChanged && Self.isPressed(code, event.flags))
        let action = joya_key(code, isDown ? 1 : 0, modifiers, hebrew ? 1 : 0, isPaused ? 1 : 0, now)

        switch action {
        case JOYA_EDIT_THEN_KEY:
            if appMode == JOYA_APP_CAREFUL && TerminalText.hides(Self.text { joya_edit_before($0, $1) }, in: appId) { joya_declined() } else { typeEdit(proxy, now) }
            return pass
        case JOYA_EDIT_INSTEAD_OF_KEY:
            typeEdit(proxy, now)
            return nil
        case JOYA_MANUAL:
            event.tapPostEvent(proxy) // Shift goes up first, so nothing we type is shifted
            if joya_manual(now) != 0 { typeEdit(proxy, now) } else if convertSelection() { typeEdit(proxy, now, selected: true) }
            return nil
        default:
            if type == .keyDown && now < settleUntil { printOnNewLayout(event, code, modifiers, hebrew) }
            return pass
        }
    }

    private func now(_ event: CGEvent) -> Int64 { Int64(event.timestamp / 1_000_000) }

    private func typeEdit(_ proxy: CGEventTapProxy, _ now: Int64, selected: Bool = false) {
        var backspaces: Int32 = 0, hebrew: Int32 = 0
        let text = Self.text { joya_edit(&backspaces, &hebrew, $0, $1) }
        // Text that is selected right after a letter was typed is the rest of a suggestion, as in the address bar of a browser. The
        // first Delete only removes that.
        if !selected && backspaces > 0 && appMode != JOYA_APP_CAREFUL && !(Focus.selectedText ?? "").isEmpty { backspaces += 1 }
        for _ in 0..<backspaces { press(proxy, Self.deleteKey, nil) }
        for unit in text.utf16 { press(proxy, 0, unit) }
        if joya_edit_caps_off() != 0 {
            capsOffUntil = now + Self.layoutSettleMs
            CapsLock.turnOff()
        }
        joya_applied()
        guard sources.hebrewIsActive != (hebrew != 0) else { return }
        settleUntil = now + Self.layoutSettleMs
        sources.select(hebrew: hebrew != 0)
    }

    private func press(_ proxy: CGEventTapProxy, _ code: CGKeyCode, _ character: UInt16?) {
        for down in [true, false] {
            guard let event = CGEvent(keyboardEventSource: nil, virtualKey: code, keyDown: down) else { return }
            event.flags = []
            event.setIntegerValueField(.eventSourceUserData, value: Self.ownEvent)
            if var character { event.keyboardSetUnicodeString(stringLength: 1, unicodeString: &character) }
            event.tapPostEvent(proxy)
        }
    }

    private func printOnNewLayout(_ event: CGEvent, _ code: Int32, _ modifiers: Int32, _ hebrew: Bool) {
        guard modifiers & ~JOYA_SHIFT == 0 else { return }
        var character = joya_char(hebrew ? 1 : 0, code, modifiers & JOYA_SHIFT)
        if character != 0 { event.keyboardSetUnicodeString(stringLength: 1, unicodeString: &character) }
    }

    private func convertSelection() -> Bool {
        guard let selected = Focus.selectedText, !selected.isEmpty, selected.utf16.count <= 5000 else { return false }
        let units = Array(selected.utf16)
        return joya_convert(units, Int32(units.count)) != 0
    }

    private static func text(_ fill: (UnsafeMutablePointer<UInt16>, Int32) -> Int32) -> String {
        var buffer = [UInt16](repeating: 0, count: 5120)
        let length = buffer.withUnsafeMutableBufferPointer { fill($0.baseAddress!, Int32($0.count)) }
        return String(decoding: buffer.prefix(Int(max(0, length))), as: UTF16.self)
    }

    private static func modifiers(_ flags: CGEventFlags) -> Int32 {
        let pairs: [(CGEventFlags, Int32)] = [(.maskShift, JOYA_SHIFT), (.maskCommand, JOYA_COMMAND), (.maskAlternate, JOYA_OPTION),
                                              (.maskControl, JOYA_CONTROL), (.maskAlphaShift, JOYA_CAPS_LOCK)]
        return pairs.reduce(0) { flags.contains($1.0) ? $0 | $1.1 : $0 }
    }

    /// Modifier keys report "changed", not "down" or "up".
    private static func isPressed(_ code: Int32, _ flags: CGEventFlags) -> Bool {
        switch code {
        case 56, 60: return flags.contains(.maskShift)
        case 54, 55: return flags.contains(.maskCommand)
        case 58, 61: return flags.contains(.maskAlternate)
        case 59, 62: return flags.contains(.maskControl)
        default: return true
        }
    }
}
