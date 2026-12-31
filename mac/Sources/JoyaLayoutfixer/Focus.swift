import ApplicationServices
import CJoya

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
    private static let readLimit = 20_000
    /// Terminals known to show their text to accessibility. When one of these gives no answer, something is wrong and we stay out.
    private static var readable: Set<String> = ["com.apple.Terminal"]

    /// The terminal may need a moment to draw the last letters, so a "no" is asked again before it counts.
    static func hides(_ typed: String, in app: String) -> Bool {
        guard let word = typed.split(separator: " ").last else { return false }
        for attempt in 0..<3 {
            if attempt > 0 { usleep(20_000) }
            guard let shown = shows(word) else { return readable.contains(app) }
            readable.insert(app)
            if shown { return false }
        }
        return true
    }

    /// nil: this terminal does not say.
    private static func shows(_ word: Substring) -> Bool? {
        guard let element = Focus.element, let length = Focus.value(element, kAXNumberOfCharactersAttribute) as? Int, length > 0,
              let text = read(element, from: max(0, length - readLimit), to: length) else { return nil }
        let line = text.split(whereSeparator: \.isNewline).last { !$0.allSatisfy(\.isWhitespace) } ?? ""
        if line.contains(word) { return true }
        let units = Array(line.utf16)
        if joya_password_prompt(units, Int32(units.count)) != 0 { return false }
        return text.contains(word) // programs that draw their own input box do not type on the last line
    }

    private static func read(_ element: AXUIElement, from start: Int, to end: Int) -> String? {
        var range = CFRange(location: start, length: end - start), result: CFTypeRef?
        guard let parameter = AXValueCreate(.cfRange, &range),
              AXUIElementCopyParameterizedAttributeValue(element, kAXStringForRangeParameterizedAttribute as CFString, parameter, &result) == .success
        else { return nil }
        return result as? String
    }
}
