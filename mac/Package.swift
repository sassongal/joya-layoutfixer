// swift-tools-version:5.9
import PackageDescription

let package = Package(
    name: "JoyaLayoutfixer",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "CJoya"),
        .executableTarget(
            name: "JoyaLayoutfixer",
            dependencies: ["CJoya"],
            linkerSettings: [.unsafeFlags(["-L../artifacts/mac", "-ljoyacore", "-Xlinker", "-rpath", "-Xlinker", "@executable_path/../Frameworks"])]),
        // Types into a real window and checks what appears. Run by CI, see docs/TESTING.md.
        .executableTarget(name: "LiveTyping"),
    ])
