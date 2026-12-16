#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Meltype Contributors
#
# Windows の手元でビルドして、IME を登録し、起動する (Git Bash で実行する。インストーラーは作らない)。
#   ./dev.sh              ビルド・登録・起動 (動いていれば入れ替える)
#   ./dev.sh start        ビルドせずに起動する (PC を再起動した後など)
#   ./dev.sh stop         終了する
#   ./dev.sh unregister   終了して、IME の登録を外す
# 予測エンジンは、先に隣の Nextoken フォルダーで ./setup.sh を実行しておく。場所が違うときは NEXTOKEN に nextoken.exe の場所を入れる。
#
# 設定と学習データは .local/data に置き、インストールした Meltype のものには触らない。
# IME の登録は PC に 1 つなので、インストールした Meltype があれば置き換わる (動いていれば終了する)。
set -euo pipefail
cd "$(dirname "$0")"

die() { echo "$1" >&2; exit 1; }
# PowerShell のスクリプトを、この実行だけ許可して動かす
ps1() { powershell.exe -NoProfile -ExecutionPolicy Bypass "$@"; }

case "$(uname -s)" in
  MINGW* | MSYS* | CYGWIN*) ;;
  *) die "Windows の Git Bash で実行してください" ;;
esac

app=.local/app
data=.local/data
exe=$app/Meltype.exe

start() {
  # 端末を閉じても残るように、切り離して起動する
  MELTYPE_DATA_DIR=$(cygpath -aw "$data") ps1 -Command "Start-Process -FilePath '$(cygpath -aw "$exe")'"
  echo "起動しました。Win + Space で Meltype を選ぶと使えます (設定はタスクトレイのアイコンから)"
}

# 動いている間は exe を上書きできない。終了コードは AppSignal.ExitResult (1 = 動いていない、3 = ほかの場所の Meltype だけが動いている)
if [ -f "$exe" ]; then
  code=0
  "$exe" --exit || code=$?
  [ "$code" -ne 2 ] || die "Meltype が終了しません。タスクトレイから終了してください"
fi
case "${1:-}" in
  stop) exit 0 ;;
  unregister)
    ps1 -File packaging/setup-ime.ps1 -Uninstall || die "登録を外せませんでした。記録: %TEMP%\\Meltype-setup-ime.log"
    exit 0
    ;;
esac
# 後から起動した Meltype は、何も言わずに終わってしまう。インストールした Meltype などが動いていれば、先に終了する
running() { ps1 -Command '(Get-Process Meltype -ErrorAction SilentlyContinue).Path' | tr -d '\r'; }
while IFS= read -r other; do
  [ -n "$other" ] || continue
  echo "動いている Meltype を終了します: $other"
  "$(cygpath -u "$other")" --exit < /dev/null || true
done <<< "$(running)"
if [[ $(tasklist.exe //FI "IMAGENAME eq Meltype.exe" //NH) == *Meltype.exe* ]]; then
  die "Meltype を終了できませんでした。タスクトレイかタスクマネージャーから終了してください: $(running)"
fi
case "${1:-}" in
  start)
    [ -f "$exe" ] || die "まだビルドしていません。./dev.sh を実行してください"
    start
    exit 0
    ;;
  '') ;;
  *) die "使い方: ./dev.sh [start|stop|unregister]" ;;
esac

[[ $'\n'$(dotnet --list-sdks 2>/dev/null) == *$'\n'11.* ]] || die ".NET 11 SDK が要ります: https://dotnet.microsoft.com/download"
command -v node >/dev/null || die "Node.js 24 以上が要ります: https://nodejs.org"
command -v cargo >/dev/null || die "rustup が要ります: https://rustup.rs"
nextoken=${NEXTOKEN:-../Nextoken/publish/nextoken.exe}
[ -f "$nextoken" ] || die "予測エンジンがありません: $nextoken (Nextoken で ./setup.sh を実行してください)"

dotnet publish src/Meltype.Windows -c Release -o "$app"
# 設定アプリは Meltype.exe の隣に置く。手元で使うだけなので、ビルドの遅い NativeAOT にしない
dotnet publish src/Meltype.Settings -c Release -r win-x64 --no-self-contained -p:PublishAot=false -o "$app"

# 漢字変換 (mozc_server) は本家のリリースから取ってくる
node tools/fetch-mozc.ts
mkdir -p "$app/mozc"
cp "native/mozc/bin/release/$(tr -d '\r\n' < native/mozc/MOZC_RELEASE)/windows/"* "$app/mozc/"

# アプリに読み込まれる DLL。毎回コンパイルし直すと遅いので、ソースが変わったときだけ
tip=native/tip/bin
if [ ! -f "$tip/x86/MeltypeTipImpl.dll.sha256" ] || [ -n "$(find native/tip \( -path native/tip/bin -o -path native/tip/obj -o -path native/tip/impl/target \) -prune -o -type f -newer "$tip/x86/MeltypeTipImpl.dll.sha256" -print)" ]; then
  ps1 -Command "& '.\\native\\tip\\build.ps1' -Architectures x64,x86; exit \$LASTEXITCODE"
fi
for arch in x64 x86; do
  mkdir -p "$app/tip/$arch"
  cp "$tip/$arch/"*.dll "$tip/$arch/"*.sha256 "$app/tip/$arch/"
done
cp native/tip/Register-Tip.ps1 "$app/tip/"
cp packaging/setup-ime.ps1 packaging/meltype-ime.ps1 "$app/"

mkdir -p "$data"
if [ ! -f "$data/config.json" ]; then
  # 版が無いと、古い設定として読み替えられる
  version=$(sed -n 's/.*const int CurrentVersion = \([0-9]*\);.*/\1/p' src/Meltype.Core/Config/Settings.cs)
  # Zenzai は llama-server を別に用意しないと動かないので OFF にする
  cat > "$data/config.json" <<JSON
{
  "SettingsVersion": $version,
  "UseZenzai": false,
  "SentencePredictorPath": "$(cygpath -am "$nextoken")"
}
JSON
fi

# 登録済みの DLL と同じなら何もしない。違えば管理者権限の確認が出る
ps1 -File "$app/setup-ime.ps1" -Source "$(cygpath -aw "$app/tip")" || die "IME を登録できませんでした。記録: %TEMP%\\Meltype-setup-ime.log"
start
