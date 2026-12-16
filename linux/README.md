# Linux 版

利用者向けの説明 (インストール・使い方・困ったとき) は [docs/LINUX.md](../docs/LINUX.md) にあります。

| 部分 | 中身 |
| --- | --- |
| IBus のエンジン (`ibus-engine-nextype`, Python) | IBus からキーを受け取り、判定の本体に渡して、変換中の文字・候補・確定を入力欄に反映する |
| fcitx5 のアドオン (`fcitx5/`, C++) | fcitx5 からキーを受け取り、判定の本体に渡す |
| 設定アプリ (`nextype-settings`) | Windows・Mac と共通の `src/Nextype.Settings` を NativeAOT でビルドしたもの。IBus・fcitx5 の設定と、アプリの一覧の「Nextype」から開く |
| 判定の本体 (`libNextypeNative.so`) | Windows 版と共通の C# の部分 (`src/Nextype.Core`) を NativeAOT で Linux 用のライブラリにしたもの |
| 漢字変換 | Mozc (mozc_server) (`native/mozc`) |
| 文脈を見た変換 (Zenzai) | llama.cpp の llama-server と zenz のモデル。llama-server は `native/zenzai/build-llama-server.sh` が `native/zenzai/zenzai.env` の版のソースからビルドし、モデルは `native/build-core-linux.sh` が取ってくる (リリースタグでは取得失敗で停止。手元のタグなしビルドだけは、モデルを取れなければ Mozc だけで変換する)。どちらも `zenzai/` に置く |

全体の仕組み・テストは [docs/dev/DEVELOPMENT.md](../docs/dev/DEVELOPMENT.md) にあります。

## ビルドする

.NET 11 SDK を使います。公式配布物の NativeAOT は glibc 2.34 を基準にビルドします。手元では、`NEXTYPE_SYSROOT` を指定しなければビルド環境の glibc が基準になります。古いディストリビューションへ配る場合は [native/build-core-linux.sh](../native/build-core-linux.sh) と [CI の sysroot 設定](../.github/actions/linux-native/action.yml) を参照してください。

Ubuntu・Debian (WSL を含む) と Fedora でビルドできます。`--setup` は、apt か dnf でビルドに要るものを入れます。

```bash
bash linux/build-cli.sh --setup --all
```

`--all` は、本体のテスト → Mozc (mozc_server) のビルド → パッケージの作成までをまとめて行います。できたものは `linux/build/Nextype-linux/` に入ります。

一部だけ行うときは、次のように分けて実行できます。

```bash
linux/build-cli.sh --test            # テストだけ
bash linux/build-cli.sh --build      # ビルドだけ
linux/build-cli.sh --package         # パッケージを作るだけ
linux/build-cli.sh --mozc --package  # Mozc (mozc_server) も作り直してパッケージにする
```

## インストールする

```bash
linux/build-cli.sh --install
```

`linux/build/Nextype-linux/` から `.deb` (apt のディストリビューション) か `.rpm` (Fedora) を作って入れます。版には `+dev.<日時>` が付くので、同じ版で何度入れ直しても、同じ版のリリース版を入れてあっても、更新として入ります。

`+dev` の版は、同じ版のリリース版より新しい扱いになります。リリース版に戻すときは、ダウングレードを明示します。

```bash
sudo apt install --allow-downgrades nextype=<版>   # apt のリポジトリから。ファイルなら ./nextype_<版>_amd64.deb
sudo dnf downgrade nextype                          # dnf のリポジトリから。ファイルなら ./nextype-<版>-1.x86_64.rpm と ./nextype-fcitx5-<版>-1.x86_64.rpm
```

入力ソースの一覧に Nextype が出てこないときは、Linux のセッションを入り直してください。
エンジンの動きを調べるときは、次のように手で起動するとログが見られます。

```bash
ibus restart
sleep 2
pkill -f ibus-engine-nextype || true
/opt/nextype/ibus-engine-nextype --version   # 版だけ確認するとき
/opt/nextype/ibus-engine-nextype
```
