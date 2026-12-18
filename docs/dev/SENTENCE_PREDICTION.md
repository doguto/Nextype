# 文章の予測

打っている途中に、前の文章から続きを予測して候補の先頭に出す。予測は別プロセスの予測エンジン (nextoken) が行い、Nextype は頼んで表示するだけ。

```mermaid
flowchart LR
    core["Composition/CompositionPredictions"] -->|"前の文章・読み"| client["Conversion/Engines/SentencePredictor"]
    client <-->|"標準入出力 / 1 行 JSON"| engine["nextoken"]
    client -->|"ResultReady (後から届く)"| core
```

| 場所 | 役割 |
|---|---|
| `src/Nextype.Core/Conversion/SentencePrediction.cs` | 境目 (`ISentencePredictor`) |
| `src/Nextype.Core/Conversion/Engines/SentencePredictor.cs` | エンジンの起動・やりとり・打ち進めたときの残りの計算 |
| `src/Nextype.Core/Composition/CompositionPredictions.cs` | どこを置き換えるかを決めて頼む |

## 決まり

- キーを処理するスレッドでは待たない。答えは Mozc・Zenzai と同じく `ConversionReady` で後から届き、`CompositionRefresh` が候補を作り直す。
- 置き換えるのは最後の文節から後ろだけ。前の文節は見えているとおりに残し、エンジンには前の文章として渡す。
- 予測どおりに打っている間は、次の答えを待たずに残りを見せる。ローマ字の途中 (きょうh) の子音は無視する。
- 入力欄の文章が短いときは、同じアプリで最近書いた文章 (`Conversion/RecentText.cs`) を前に足して渡す。メモリの中だけに持つ。覚えないように求める入力欄と、設定「学習」が OFF のときは使わない。手がかりが何も無ければ予測しない。
- 設定「文章の予測: 画面の文字を読むアプリ」(既定は `Discord.exe`) のアプリでは、入力欄の真上 (横に重なる列) に見えている文字を UI Automation で読み、入力欄の文章の前に足す (`Conversion/ScreenText.cs`・`Conversion/ScreenLines.cs`・Windows の `Composition/ScreenReader.cs`)。チャットの相手の発言を手がかりにするためで、会話データでは、相手の発言も見せると当たりを出せた割合が 22% から 27% に上がった。
  - 入力欄に近いものから 300 文字まで。時刻・日付だけの表示は除く。画面には自分が送った文も見えているので、使えるときは最近書いた文章の代わりにする。
  - 読むのは、入力欄に入ったときと、使うときに 3 秒より古くなっていたとき。ウィンドウの要素を全部読むので 100〜200ms かかる (Discord)。フォーカスを調べるスレッドとは別のスレッドで読み、入力を待たせない。2 分より古いものは使わない。
  - 読んだ文字はメモリの中だけに持ち、ログ・履歴・ファイルには書かない。パスワード欄・覚えないように求める入力欄・設定「学習」が OFF のときは使わない。
- これまでに確定した語句・登録した語は、エンジンが使えるときは直接は出さない。打ちかけの続きになるもの 3 つまでをエンジンに渡し、前の文章に合うものだけが候補になる。エンジンが使えないときは、本家と同じように出す。
- 確定した文節を、前の文章と一緒にエンジンに知らせる (`LearningEffect.Sentence`)。エンジンが `sentence-history.tsv` に追記し、使った回数と直前の文字から、その人の言い回しを候補に出す。覚えないように求める入力欄と、設定「学習」が OFF のときは知らせない。学習データのリセットと「最近の分を消す」は、このファイルにも効く。
- 確信度が下限に届かないときは、一番確かな 1 つだけを出す。
- 打っている間に出すのは、打ったキーを出す小さい行 1 つだけ (`CompositionPredictions.SingleRow`)。予測の候補も「もしかして」もそこに並べ、Tab で選ぶ。候補の一覧は、Space で変換を始めてから出す。
- 見えている予測は、答えが届いても別のものに入れ替えない (次に打ったときに変わる)。
- エンジンに渡すのは、前の文章・読み・覚えている語句・候補の数・確信度の下限だけ。受け取るのは、文字・読み・確信度だけ。Nextype の内部のデータは渡さない。
- エンジンが無い・落ちた・版が合わないときは、予測が出ないだけで、入力はそのまま続く。1 分後から、間隔を延ばしながら起動し直す。

## やりとり

エンジンは起動してモデルを読み終えると `{"protocol":1}` を 1 行出す。その後は次の形。新しい依頼が届いたら、終わっていない前の依頼には答えない。

```json
{"id":1,"context":"お世話になっております。","reading":"よろ","count":1,"minConfidence":0.4,"phrases":[{"text":"宜しくどうぞ","reading":"よろしくどうぞ","count":2}]}
{"id":1,"predictions":[{"text":"よろしくお願い","reading":"よろしくおねがい","confidence":0.46}]}
```

## 手元で動かす

[Nextoken](https://github.com/doguto/Nextoken) を隣に置き、Git Bash で順に実行する。ビルドして IME を登録し、起動する (登録のときに管理者権限の確認が出る)。

```sh
(cd ../Nextoken && ./setup.sh)
./dev.sh
```

.NET 11 SDK・rustup・Visual Studio の「C++ によるデスクトップ開発」・[GitHub CLI](https://cli.github.com) (`gh auth login` でログインしておく) が要る。
PC を再起動した後は `./dev.sh start`、登録を外すのは `./dev.sh unregister`。

エンジンの場所は、設定「文章の予測: エンジンの場所」(`SentencePredictorPath`) に書く (`dev.sh` は最初の 1 回だけ自動で書く)。空なら、アプリのフォルダーの `nextoken\nextoken.exe` を使う。

## 本家との違い

Windows で Meltype と並べて入れられるように、IME の ID・登録先・パイプ・データフォルダーを分け、ソースの名前もすべて Nextype に変えている。
変えない名前 (著作権の表示・本家の URL・`mozc_server` が読む環境変数・バックアップの形式など) は `tools/rename-upstream.ts` に書いてある。
自動更新は止めている (`Updater.Automatic`)。

本家の変更は `tools/sync-upstream.sh` で取り込む。本家のソースに同じ名前の変更をかけてからマージするので、名前の違いでは衝突しない。
