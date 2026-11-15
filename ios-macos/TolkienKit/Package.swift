// swift-tools-version:5.9
// LAYOUT SCAFFOLD — never compiled (written on Linux, no Swift toolchain). See ../LAYOUT.md.
import PackageDescription

let package = Package(
    name: "TolkienKit",
    platforms: [.iOS(.v17), .macOS(.v14)],
    products: [.library(name: "TolkienKit", targets: ["TolkienKit"])],
    targets: [
        .target(name: "TolkienKit"),
        .testTarget(name: "TolkienKitTests", dependencies: ["TolkienKit"]),
    ]
)
