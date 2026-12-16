# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
#
# fcitx5 のアドオン。本体などを置いた場所 (nextype の $out/lib/nextype) を埋め込んでビルドする。
# fcitx5 は ABI が合わないアドオンを読まないので、それを読む fcitx5 と同じ pkgs でビルドする。
{
  lib,
  stdenv,
  cmake,
  ctestCheckHook,
  fcitx5,
  nextype,
}:
stdenv.mkDerivation (finalAttrs: {
  pname = "fcitx5-nextype";
  inherit (nextype) version;

  src = lib.fileset.toSource {
    root = ../../linux/fcitx5;
    fileset = ../../linux/fcitx5;
  };

  nativeBuildInputs = [ cmake ];
  buildInputs = [ fcitx5 ];

  cmakeFlags = [
    "-DNEXTYPE_DIR=${nextype}/lib/nextype"
    (lib.cmakeBool "BUILD_TESTING" finalAttrs.doCheck)
    "-DFCITX5_KEYBOARD_CONF=${fcitx5}/share/fcitx5/addon/keyboard.conf"
  ];

  # fcitx5 のテスト用のフロントエンドでキーを送り、確定した文字と候補を見る。
  # 期待は Mozc なし (かなのまま確定) なので、linux.yml と同じく本体だけを置いた NEXTYPE_DIR を渡す
  doCheck = true;
  nativeCheckInputs = [ ctestCheckHook ];
  preCheck = ''
    export HOME=$TMPDIR NEXTYPE_DIR=$TMPDIR/native-only
    mkdir -p $NEXTYPE_DIR
    ln -s ${nextype}/lib/nextype/libNextypeNative.so $NEXTYPE_DIR/
  '';

  meta = {
    description = "半角/全角 を押さずに日本語と英語を打ち分ける日本語入力 (fcitx5 のアドオン)";
    homepage = "https://github.com/meltype/Meltype";
    license = lib.licenses.gpl3Plus;
    inherit (nextype.meta) platforms;
  };
})
