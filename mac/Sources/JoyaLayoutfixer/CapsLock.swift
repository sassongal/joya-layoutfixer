import Dispatch
import IOKit
import IOKit.hid
import IOKit.hidsystem

enum CapsLock {
    /// Off the main thread: the system may take a moment, and the keyboard waits for the caller.
    static func turnOff() {
        DispatchQueue.global(qos: .userInteractive).async {
            let service = IOServiceGetMatchingService(kIOMainPortDefault, IOServiceMatching(kIOHIDSystemClass))
            guard service != 0 else { return }
            defer { IOObjectRelease(service) }
            var connection: io_connect_t = 0
            guard IOServiceOpen(service, mach_task_self_, UInt32(kIOHIDParamConnectType), &connection) == KERN_SUCCESS else { return }
            defer { IOServiceClose(connection) }
            IOHIDSetModifierLockState(connection, Int32(kIOHIDCapsLockState), false)
        }
    }
}
