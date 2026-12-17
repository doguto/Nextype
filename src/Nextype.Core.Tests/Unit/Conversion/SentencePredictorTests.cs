// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using System.Runtime.Versioning;
using Nextype.Conversion;
using Nextype.Conversion.Engines;

namespace Nextype.Tests;

/// <summary>予測エンジンのプロセスとのやりとり (エンジンはシェルの偽物)。</summary>
[UnsupportedOSPlatform("windows")]
public static class SentencePredictorTests
{
    /// <summary>どの依頼にも「今日は天気がいい」と答える。依頼の id は 1 から順に増えるので、数えて返す。</summary>
    private const string Answering = """
        #!/bin/sh
        echo '{"protocol":1}'
        n=0
        while read -r line; do
          n=$((n+1))
          echo "{\"id\":$n,\"predictions\":[{\"text\":\"今日は天気がいい\",\"reading\":\"きょうはてんきがいい\",\"confidence\":0.5}]}"
        done
        """;

    private static (SentencePredictor Predictor, SemaphoreSlim Ready) Start(string script)
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("nextype-sentence").FullName, "engine");
        File.WriteAllText(path, script);
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var ready = new SemaphoreSlim(0);
        var predictor = new SentencePredictor(path);
        predictor.ResultReady += () => ready.Release();
        return (predictor, ready);
    }

    private static string Texts(IReadOnlyList<SentencePrediction> predictions) => string.Join(",", predictions.Select(p => p.Text));

    [Fact]
    public static void Answer_ArrivesLater_AndStaysWhileTypingAlongIt()
    {
        if (OperatingSystem.IsWindows()) return;
        var (predictor, ready) = Start(Answering);
        using var _ = predictor;
        var first = new SentenceQuery("", "", "きょう", "きょう");
        Assert.Empty(predictor.Predict(first, 1, 0.4f, [])!);
        Assert.True(ready.Wait(TimeSpan.FromSeconds(10)), "答えが届かない");
        Assert.Equal("今日は天気がいい", Texts(predictor.Predict(first, 1, 0.4f, [])!));

        // 予測どおりに打っている間は、次の答えを待たずに残りを見せる。文節が分かれたら、分かれた所から後ろだけ
        Assert.Equal("今日は天気がいい", Texts(predictor.Remaining(new("", "", "きょうは", "きょうは"))));
        Assert.Equal("天気がいい", Texts(predictor.Remaining(new("", "今日は", "て", "きょうはて"))));
        // 違う方へ打った・打つ方が早い・前の文章が変わったら、見せない
        Assert.Empty(predictor.Remaining(new("", "", "きょうの", "きょうの")));
        Assert.Empty(predictor.Remaining(new("", "", "きょうはてんきがい", "きょうはてんきがい")));
        Assert.Empty(predictor.Remaining(new("はい。", "", "きょうは", "きょうは")));
        // 読みを消して短くしたら、頼み直すまで見せない
        Assert.Empty(predictor.Remaining(new("", "", "きょ", "きょ")));
    }

    [Fact]
    public static void Answer_DoesNotReplaceWhatIsShown()
    {
        if (OperatingSystem.IsWindows()) return;
        // 1 回目と 2 回目で違う予測を返すエンジン
        var (predictor, ready) = Start("""
            #!/bin/sh
            echo '{"protocol":1}'
            read -r line
            echo '{"id":1,"predictions":[{"text":"今日は天気がいい","reading":"きょうはてんきがいい","confidence":0.5}]}'
            read -r line
            echo '{"id":2,"predictions":[{"text":"京は寒い","reading":"きょうはさむい","confidence":0.5}]}'
            read -r line
            """);
        using var _ = predictor;
        predictor.Predict(new("", "", "きょう", "きょう"), 1, 0.4f, []);
        Assert.True(ready.Wait(TimeSpan.FromSeconds(10)), "答えが届かない");
        var next = new SentenceQuery("", "", "きょうは", "きょうは");
        Assert.Equal("今日は天気がいい", Texts(predictor.Predict(next, 1, 0.4f, [])!));
        Assert.True(ready.Wait(TimeSpan.FromSeconds(10)), "答えが届かない");
        Assert.Equal("今日は天気がいい", Texts(predictor.Predict(next, 1, 0.4f, [])!));
        // 次に打ったときは、新しい答えの続き
        Assert.Equal("京は寒い", Texts(predictor.Predict(new("", "", "きょうはさ", "きょうはさ"), 1, 0.4f, [])!));
        predictor.Forget("京は寒い");
        Assert.Empty(predictor.Remaining(new("", "", "きょうはさ", "きょうはさ")));
    }

    [Fact]
    public static void BrokenEngine_PredictsNothing()
    {
        if (OperatingSystem.IsWindows()) return;
        var (predictor, ready) = Start("#!/bin/sh\necho '{\"protocol\":99}'\n");
        using var _ = predictor;
        Assert.Empty(predictor.Predict(new("", "", "きょう", "きょう"), 1, 0.4f, []) ?? []);
        Assert.True(!ready.Wait(TimeSpan.FromMilliseconds(500)), "版の合わないエンジンの答えを使った");
        using var missing = new SentencePredictor("/no/such/engine");
        Assert.Null(missing.Predict(new("", "", "きょう", "きょう"), 1, 0.4f, []));
    }
}
