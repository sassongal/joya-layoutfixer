import ApplicationServices

/// Reads the focused text field through the accessibility API. Each call may ask another app, so it is only used when a fix or a
/// manual conversion is about to happen, never on ordinary keys.
enum Focus {
    private static let system: AXUIElement = {
        let element = AXUIElementCreateSystemWide()
        AXUIElementSetMessagingTimeout(element, 0.15) // an app that hangs must not hold up the keyboard
        return element
    }()

    static var element: AXUIElement? { value(system, kAXFocusedUIElementAttribute).map { $0 as! AXUIElement } }

    static var selectedText: String? { element.flatMap { value($0, kAXSelectedTextAttribute) as? String } }

    static func value(_ element: AXUIElement, _ attribute: String) -> CFTypeRef? {
        var result: CFTypeRef?
        return AXUIElementCopyAttributeValue(element, attribute as CFString, &result) == .success ? result : nil
    }
}

/// A terminal that does not show what is typed is asking for a password.
enum TerminalText {
    private static let tail = 400

    /// True only when the terminal can be read and the word is not at its end. Terminals that cannot be read answer false.
    static func hides(_ typed: String) -> Bool {
        guard let word = typed.split(separator: " ").last, let element = Focus.element, let length = Focus.value(element, kAXNumberOfCharactersAttribute) as? Int,
              length > 0 else { return false }
        var range = CFRange(location: max(0, length - tail), length: min(tail, length))
        guard let parameter = AXValueCreate(.cfRange, &range) else { return false }
        var result: CFTypeRef?
        guard AXUIElementCopyParameterizedAttributeValue(element, kAXStringForRangeParameterizedAttribute as CFString, parameter, &result) == .success,
              let text = result as? String else { return false }
        return !text.contains(word)
    }
}
