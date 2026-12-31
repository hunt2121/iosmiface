// swift-tools-version:5.9
// SPDX-License-Identifier: LicenseRef-BandFace
import PackageDescription

let package = Package(
    name: "BandFaceKit",
    platforms: [
        .iOS(.v16),
        .macOS(.v13),
    ],
    products: [
        .library(name: "BandFaceKit", targets: ["BandFaceKit"]),
        .library(name: "FaceCompiler", targets: ["FaceCompiler"]),
        .executable(name: "wfc", targets: ["wfc"]),
    ],
    targets: [
        .target(
            name: "BandFaceKit",
            linkerSettings: [.linkedLibrary("sqlite3")]
        ),
        // Компілятор циферблатів (порт WatchfaceCompiler 0.9.8)
        .target(name: "FaceCompiler", dependencies: ["BandLua"]),
        // Lua 5.4 (MIT) для превʼю циферблатів, написаних на Lua
        .target(name: "BandLua", exclude: ["preview.lua", "embed.py", "lua/LICENSE"]),
        .executableTarget(name: "wfc", dependencies: ["FaceCompiler"]),
        .testTarget(
            name: "BandFaceKitTests",
            dependencies: ["BandFaceKit"]
        ),
        .testTarget(
            name: "FaceCompilerTests",
            dependencies: ["FaceCompiler"]
        ),
    ]
)
