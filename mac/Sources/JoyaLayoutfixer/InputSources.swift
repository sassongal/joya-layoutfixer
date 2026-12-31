import Carbon
import CJoya

/// The English and Hebrew keyboard layouts turned on in macOS: which one is active, switching, and what each key prints.
/// Main thread only, like the Text Input Source calls it uses.
final class InputSources {
    private(set) var english: TISInputSource?
    private(set) var hebrew: TISInputSource?
    /// nil while another language is active: nothing is fixed then.
    private(set) var hebrewIsActive: Bool?

    var ready: Bool { english != nil && hebrew != nil }

    init() {
        reload()
        let center = DistributedNotificationCenter.default()
        center.addObserver(forName: .init(kTISNotifySelectedKeyboardInputSourceChanged as String), object: nil, queue: .main) { [weak self] _ in
            self?.readActive()
        }
        center.addObserver(forName: .init(kTISNotifyEnabledKeyboardInputSourcesChanged as String), object: nil, queue: .main) { [weak self] _ in
            self?.reload()
        }
    }

    func select(hebrew wantsHebrew: Bool) {
        guard let source = wantsHebrew ? hebrew : english else { return }
        hebrewIsActive = wantsHebrew // the keys that follow already count as typed on this layout
        TISSelectInputSource(source)
    }

    func readActive() {
        let active = TISCopyCurrentKeyboardLayoutInputSource().takeRetainedValue()
        switch Self.language(of: active) {
        case "he": hebrewIsActive = true
        case "en": hebrewIsActive = false
        default: hebrewIsActive = nil
        }
    }

    private func reload() {
        let wasReady = ready
        let filter = [kTISPropertyInputSourceCategory: kTISCategoryKeyboardInputSource,
                      kTISPropertyInputSourceType: kTISTypeKeyboardLayout] as CFDictionary
        let layouts = TISCreateInputSourceList(filter, false).takeRetainedValue() as! [TISInputSource]
        english = layouts.first { Self.language(of: $0) == "en" }
        hebrew = layouts.first { Self.language(of: $0) == "he" }
        if ready && !wasReady { teachKeys() }
        readActive()
    }

    /// Tells the engine what every key prints, unshifted keys first (it prefers the first key that gives a character).
    private func teachKeys() {
        for modifiers in [0, JOYA_SHIFT, JOYA_CAPS_LOCK, JOYA_SHIFT | JOYA_CAPS_LOCK] {
            for (source, isHebrew) in [(english!, false), (hebrew!, true)] {
                for code in 0...50 {
                    if let ch = Self.character(source, code: UInt16(code), modifiers: modifiers) {
                        joya_add_key(isHebrew ? 1 : 0, Int32(code), modifiers, ch)
                    }
                }
            }
        }
    }

    private static func language(of source: TISInputSource) -> String? {
        guard let pointer = TISGetInputSourceProperty(source, kTISPropertyInputSourceLanguages) else { return nil }
        return (Unmanaged<CFArray>.fromOpaque(pointer).takeUnretainedValue() as? [String])?.first
    }

    private static func character(_ source: TISInputSource, code: UInt16, modifiers: Int32) -> UInt16? {
        guard let pointer = TISGetInputSourceProperty(source, kTISPropertyUnicodeKeyLayoutData) else { return nil }
        let data = Unmanaged<CFData>.fromOpaque(pointer).takeUnretainedValue()
        guard let bytes = CFDataGetBytePtr(data) else { return nil }
        let state = (modifiers & JOYA_SHIFT != 0 ? shiftKey >> 8 : 0) | (modifiers & JOYA_CAPS_LOCK != 0 ? alphaLock >> 8 : 0)
        var deadKeys: UInt32 = 0
        var length = 0
        var characters = [UInt16](repeating: 0, count: 4)
        let status = bytes.withMemoryRebound(to: UCKeyboardLayout.self, capacity: 1) {
            UCKeyTranslate($0, code, UInt16(kUCKeyActionDown), UInt32(state), UInt32(LMGetKbdType()),
                           OptionBits(kUCKeyTranslateNoDeadKeysMask), &deadKeys, 4, &length, &characters)
        }
        // Return, Tab and Space end words and are handled by the engine itself.
        guard status == noErr, length == 1, characters[0] > 0x20, characters[0] != 0x7F else { return nil }
        return characters[0]
    }
}
