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
# 設定と学習データは %LOCALAPPDATA%\Nextype に置く。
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
data=$(cygpath -u "$LOCALAPPDATA")/Nextype
exe=$app/Nextype.exe

start() {
  # 端末を閉じても残るように、切り離して起動する
  ps1 -Command "Start-Process -FilePath '$(cygpath -aw "$exe")'"
  echo "起動しました。Win + Space で Nextype を選ぶと使えます (設定はタスクトレイのアイコンから)"
}

# 動いている間は exe を上書きできない。終了コードは AppSignal.ExitResult (1 = 動いていない、2 = 終了しない、3 = ほかの場所の Nextype だけが動いている)
if [ -f "$exe" ]; then
  code=0
  "$exe" --exit || code=$?
  case "$code" in
    2) die "Nextype が終了しません。タスクトレイから終了してください" ;;
    3) die "ほかの場所でビルドした Nextype が動いています。タスクトレイから終了してください" ;;
  esac
fi
case "${1:-}" in
  stop) exit 0 ;;
  unregister)
    ps1 -File packaging/setup-ime.ps1 -Uninstall || die "登録を外せませんでした。記録: %TEMP%\\Nextype-setup-ime.log"
    exit 0
    ;;
esac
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
command -v cargo >/dev/null || die "rustup が要ります: https://rustup.rs"
nextoken=${NEXTOKEN:-../Nextoken/publish/nextoken.exe}
[ -f "$nextoken" ] || die "予測エンジンがありません: $nextoken (Nextoken で ./setup.sh を実行してください)"

# 漢字変換 (mozc_server)。本家のリリースにはまだ入っていないので、本家の CI が main からビルドしたものを取ってくる。
# 自分でビルドするなら native/mozc/Build-Mozc.ps1 (1 時間ほどかかる)。どちらも同じ場所に置く
mozc=native/mozc/bin
if [ ! -f "$mozc/mozc_server.exe" ]; then
  command -v gh >/dev/null || die "漢字変換エンジンを取ってくるのに GitHub CLI が要ります: winget install GitHub.cli を実行し、端末を開き直して gh auth login でログインしてください"
  gh auth status >/dev/null 2>&1 || die "GitHub CLI にログインしてください: gh auth login"
  # 本家以外のリポジトリの同じ名前のブランチは除く
  run=$(gh api 'repos/meltype/Meltype/actions/artifacts?name=mozc-helper&per_page=100' \
    --jq '[.artifacts[] | select(.expired == false and .workflow_run.head_branch == "main" and .workflow_run.head_repository_id == .workflow_run.repository_id)][0].workflow_run.id // empty')
  [ -n "$run" ] || die "本家の CI に、取ってこられる漢字変換エンジンがありません (置いてあるのは 7 日間だけ)。native/mozc/Build-Mozc.ps1 でビルドしてください"
  echo "漢字変換エンジンを取得: https://github.com/meltype/Meltype/actions/runs/$run"
  gh run download "$run" --repo meltype/Meltype --name mozc-helper --dir "$mozc"
  [ -f "$mozc/mozc_server.exe" ] || die "取ってきたものに mozc_server.exe がありません: $mozc"
fi

dotnet publish src/Nextype.Windows -c Release -o "$app"
# 設定アプリは Nextype.exe の隣に置く。手元で使うだけなので、ビルドの遅い NativeAOT にしない
dotnet publish src/Nextype.Settings -c Release -r win-x64 --no-self-contained -p:PublishAot=false -o "$app"

mkdir -p "$app/mozc"
find "$mozc" -maxdepth 1 -type f -exec cp {} "$app/mozc/" \;

# アプリに読み込まれる DLL。毎回コンパイルし直すと遅いので、ソースが変わったときだけ
tip=native/tip/bin
if [ ! -f "$tip/x86/NextypeTipImpl.dll.sha256" ] || [ -n "$(find native/tip \( -path native/tip/bin -o -path native/tip/obj -o -path native/tip/impl/target \) -prune -o -type f -newer "$tip/x86/NextypeTipImpl.dll.sha256" -print)" ]; then
  ps1 -Command "& '.\\native\\tip\\build.ps1' -Architectures x64,x86; exit \$LASTEXITCODE"
fi
for arch in x64 x86; do
  mkdir -p "$app/tip/$arch"
  cp "$tip/$arch/"*.dll "$tip/$arch/"*.sha256 "$app/tip/$arch/"
done
cp native/tip/Register-Tip.ps1 "$app/tip/"
cp packaging/setup-ime.ps1 packaging/nextype-ime.ps1 "$app/"

mkdir -p "$data"
if [ ! -f "$data/config.json" ]; then
  # 版が無いと、古い設定として読み替えられる
  version=$(sed -n 's/.*const int CurrentVersion = \([0-9]*\);.*/\1/p' src/Nextype.Core/Config/Settings.cs)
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
ps1 -File "$app/setup-ime.ps1" -Source "$(cygpath -aw "$app/tip")" || die "IME を登録できませんでした。記録: %TEMP%\\Nextype-setup-ime.log"
start
