// swift-tools-version:6.1
// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors
//
// Nextype の Mac 版 (Input Method Kit の IME)。ビルドとインストールは build.sh で行う。
// 英語 / 日本語の判定・漢字変換 (Mozc (mozc_server) を起動する) などの本体は、C# の Nextype.Core を NativeAOT で
// libNextypeNative.dylib にしたものを dlopen で読み込む。

import PackageDescription

let package = Package(
    name: "NextypeIME",
    platforms: [.macOS("14.0")],
    targets: [
        .executableTarget(
            name: "NextypeIME",
            path: "Sources/NextypeIME",
            linkerSettings: [
                .linkedFramework("InputMethodKit"),
                .linkedFramework("Carbon"),
            ]
        ),
        // 入力ソースの登録をやり直す小さな道具 (#134)。Nextype.app に入れて、install.sh / build.sh が
        // 入れ替えたあとに呼ぶ。
        .executableTarget(
            name: "RegisterInputSource",
            path: "Sources/RegisterInputSource",
            linkerSettings: [
                .linkedFramework("Carbon"),
            ]
        ),
        .executableTarget(
            name: "InstallSupport",
            path: "Sources/InstallSupport"
        ),
        .testTarget(
            name: "NextypeIMETests",
            dependencies: ["NextypeIME"],
            path: "Tests/NextypeIMETests"
        ),
    ],
    swiftLanguageModes: [.v5]
)
