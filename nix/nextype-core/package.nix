# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
#
# 本体 libNextypeNative.so (src/Nextype.Core.CApi を NativeAOT の共有ライブラリにしたもの)。
# deps.json は NuGet のパッケージの lock。Core・CApi の PackageReference を変えたら作り直す:
#   nix build .#nextype-core.fetch-deps && ./result nix/nextype-core/deps.json
{
  lib,
  buildDotnetModule,
  dotnetCorePackages,
  patchelf,
  clang,
  zlib,
  icu,
  nextypeVersion,
}:
buildDotnetModule {
  pname = "nextype-core";
  version = nextypeVersion;

  src = lib.fileset.toSource {
    root = ../..;
    fileset = lib.fileset.unions [
      ../../.editorconfig
      ../../global.json
      ../../nuget.config
      ../../src/Directory.Build.props
      ../../src/Nextype.Core
      ../../src/Nextype.Core.CApi
      ../../dictionaries/words
      ../../dictionaries/tables
      ../../native/mozc/src
    ];
  };

  projectFile = "src/Nextype.Core.CApi/Nextype.Core.CApi.csproj";
  nugetDeps = ./deps.json;
  dotnet-sdk = dotnetCorePackages.sdk_11_0;
  selfContainedBuild = true;
  # restore にも渡す (PublishAot=true のときだけ ILCompiler のパッケージを restore する)
  dotnetFlags = [
    "-p:PublishAot=true"
    "-p:NativeLib=Shared"
    "-p:TreatWarningsAsErrors=true"
  ];
  # 共有ライブラリなので、$out/bin に起動用のラッパーを作らない
  executables = [ ];

  # clang は NativeAOT のリンクに使う
  nativeBuildInputs = [
    clang
    patchelf
  ];
  buildInputs = [ zlib ];

  # publish の出力のうち、要るのは本体だけ (ほかはデバッグ情報)
  postInstall = ''
    find $out/lib/nextype-core -type f ! -name libNextypeNative.so -delete
  '';

  # 本体は ICU を NEEDED に持たず dlopen で読む (InvariantGlobalization=false) ので RUNPATH に足す。
  # fixupPhase の shrink-rpath は NEEDED に無い場所を消すので、その後の postFixup で足す
  # (autoPatchelfHook の runtimeDependencies は実行ファイルにしか足さない)
  postFixup = ''
    patchelf --add-rpath ${lib.getLib icu}/lib $out/lib/nextype-core/libNextypeNative.so
  '';

  meta = {
    description = "Nextype の本体 (libNextypeNative.so)";
    homepage = "https://github.com/meltype/Meltype";
    license = lib.licenses.gpl3Plus;
    platforms = [
      "x86_64-linux"
      "aarch64-linux"
    ];
  };
}
