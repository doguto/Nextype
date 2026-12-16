# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
#
# Nextype の Linux 版のうち、fcitx5 のアドオン (fcitx5-nextype) 以外: 本体・Mozc・Zenzai・設定アプリ・IBus のエンジン。
# linux/build.sh の出力 (Nextype-linux) と同じ形のフォルダーを部品のパッケージから組み立て、linux/stage.sh で $out に並べる。
# 本体などは $out/lib/nextype (stage.sh の --nextype-dir) に入る。
{
  lib,
  stdenv,
  linkFarm,
  replaceVars,
  makeWrapper,
  fontconfig,
  gobject-introspection,
  wrapGAppsNoGuiHook,
  ibus,
  python3,
  xvfb-run,
  makeFontsConf,
  dejavu_fonts,
  nextypeVersion,
  nextype-core,
  nextype-settings,
  mozc-server,
  llama-server,
  zenz-model,
  zenzaiEnv,
}:
let
  python = python3.withPackages (ps: [ ps.pygobject3 ]);
  # IBus の GI overrides (gi/overrides/IBus.py)。エンジンが使う IBus.Property(type=...) などはこれが無いと TypeError になる
  ibusOverrides = "${ibus}/${python3.sitePackages}";

  # Avalonia はフォントが 1 つも無いと落ちるので、sandbox の中で設定アプリを起動するテストに渡す
  testFonts = makeFontsConf { fontDirectories = [ dejavu_fonts ]; };

  # linux/build.sh の出力のうち、fcitx5/ 以外
  assembled = linkFarm "Nextype-linux" {
    "libNextypeNative.so" = "${nextype-core}/lib/nextype-core/libNextypeNative.so";
    "nextype-settings" = "${nextype-settings}/lib/nextype-settings/NextypeSettings";
    "libSkiaSharp.so" = "${nextype-settings}/lib/nextype-settings/libSkiaSharp.so";
    "libHarfBuzzSharp.so" = "${nextype-settings}/lib/nextype-settings/libHarfBuzzSharp.so";
    "mozc" = mozc-server;
    "zenzai/llama-server" = lib.getExe' llama-server "llama-server";
    "zenzai/${zenzaiEnv.ZENZ_NAME}" = zenz-model;
    "nextype.xml" = replaceVars ../../linux/nextype.xml {
      VERSION = nextypeVersion;
      # stage.sh が置き換える
      DIR = null;
    };
    "ibus-engine-nextype" = ../../linux/ibus-engine-nextype;
    "ibus-setup-nextype.desktop" = ../../linux/ibus-setup-nextype.desktop;
    "icon.png" = ../../linux/icon.png;
    "LICENSE" = ../../LICENSE;
    "THIRD-PARTY-NOTICES.md" = ../../THIRD-PARTY-NOTICES.md;
  };
in
stdenv.mkDerivation {
  pname = "nextype";
  version = nextypeVersion;

  src = lib.fileset.toSource {
    root = ../..;
    fileset = lib.fileset.unions [
      ../../linux/stage.sh
      # linux/tests/test_virtual_key.py が読む
      ../../linux/ibus-engine-nextype
      ../../linux/tests
    ];
  };
  postPatch = ''
    patchShebangs --build linux/stage.sh
  '';

  nativeBuildInputs = [
    makeWrapper
    gobject-introspection
    wrapGAppsNoGuiHook
  ];
  # python は ibus-engine-nextype の shebang (patchShebangs)、ibus は GI_TYPELIB_PATH に入れる typelib
  buildInputs = [
    ibus
    python
  ];

  dontConfigure = true;
  dontBuild = true;

  installPhase = ''
    runHook preInstall
    linux/stage.sh --prefix $out --nextype-dir $out/lib/nextype ${assembled} /
    runHook postInstall
  '';

  # IBus のエンジンのテスト。test_integration.py は本物の Mozc で変換する。ibus-engine-nextype を Python のモジュールとして読むので、
  # postFixup のラッパーでなく、ラッパーが起動するスクリプト (.ibus-engine-nextype-wrapped) を渡す。
  # 設定アプリは、dlopen で読むライブラリ (部品のパッケージで RUNPATH に足したもの) が揃っているかを見る:
  # X サーバーで起動し、落ちずに開いたままでいるか (timeout で止まると 124)。linux.yml の .deb のテストと同じ
  doInstallCheck = true;
  nativeInstallCheckInputs = [ xvfb-run ];
  installCheckPhase = ''
    runHook preInstallCheck
    export HOME=$TMPDIR PYTHONPATH=${ibusOverrides}
    python3 linux/tests/test_virtual_key.py
    mkdir $TMPDIR/ibus-engine
    ln -s $out/lib/nextype/.ibus-engine-nextype-wrapped $TMPDIR/ibus-engine/ibus-engine-nextype
    timeout 300 python3 linux/tests/test_integration.py $TMPDIR/ibus-engine
    $out/lib/nextype/ibus-engine-nextype --version
    $out/lib/nextype/zenzai/llama-server --version

    status=0
    FONTCONFIG_FILE=${testFonts} NEXTYPE_DATA_DIR=$TMPDIR/settings-data timeout 15 xvfb-run -a $out/lib/nextype/nextype-settings || status=$?
    if [ "$status" -ne 124 ]; then
      echo "nextype-settings が終了しました (終了コード $status)" >&2
      exit 1
    fi
    runHook postInstallCheck
  '';

  # 部品のパッケージで RUNPATH に足した、dlopen で読むライブラリ (ICU・X11 など) を shrink-rpath が消さないようにする
  dontPatchELF = true;
  # NativeAOT のものは部品のパッケージでビルドしたときに strip してある
  dontStrip = true;
  # wrapGAppsHook が包むのは $out/bin と $out/libexec。包むのは IBus のエンジンだけ
  dontWrapGApps = true;
  # 設定アプリは既定のフォントを fc-match で選び、fc-match が無いと Noto Sans CJK JP にする (無ければ起動時に落ちる)。
  # 利用者の fc-match を優先するので suffix
  postFixup = ''
    wrapGApp $out/lib/nextype/ibus-engine-nextype --prefix PYTHONPATH : ${ibusOverrides}
    wrapProgram $out/lib/nextype/nextype-settings --suffix PATH : ${lib.getBin fontconfig}/bin
  '';

  meta = {
    description = "半角/全角 を押さずに日本語と英語を打ち分ける日本語入力 (本体・設定アプリ・IBus のエンジン)";
    homepage = "https://github.com/meltype/Meltype";
    license = with lib.licenses; [
      gpl3Plus
      bsd3 # Mozc
      mit # llama.cpp
      asl20 # zenz
    ];
    # NixOS の i18n.inputMethod.ibus.engines は、これが無いパッケージを型の検査で弾く
    isIbusEngine = true;
    mainProgram = "nextype-settings";
    platforms = mozc-server.meta.platforms;
  };
}
