// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using Nextype.Conversion;
using Nextype.Input;
using Nextype.Learning;
using static Nextype.DevTools.TypingHarness;

namespace Nextype.Tests;

/// <summary>前の文章からの予測 (予測エンジンの答えは偽物)。</summary>
public static class SentencePredictionTests
{
    private sealed class FakePredictor(params (string Reading, string Text)[] answers) : ISentencePredictor
    {
        public List<SentenceQuery> Queries { get; } = [];

        public IReadOnlyList<SentencePrediction> Predict(SentenceQuery query, int count, float minConfidence)
        {
            Queries.Add(query);
            return [.. answers.Where(a => a.Reading == query.Reading).Take(count).Select(a => new SentencePrediction(a.Text))];
        }

        public event Action? ResultReady { add { } remove { } }
    }

    private static Keyboard New(FakePredictor predictor, bool live = false) =>
        new(live: live, predictor: new Predictor(new PhraseHistory(null), null, null), sentencePredictor: predictor);

    [Fact]
    public static void Tab_TakesThePrediction_EnterCommitsIt()
    {
        var predictor = new FakePredictor(("よろ", "よろしくお願いします"));
        var k = New(predictor);
        k.Type("yoro");
        Assert.Equal("よろしくお願いします", string.Join(",", k.Host.View!.Predictions ?? []));
        Assert.Equal("よろ", k.Showing);
        k.Press(VirtualKeys.Tab);
        Assert.Equal("よろしくお願いします", k.Showing);
        k.Press(VirtualKeys.Return);
        Assert.Equal("よろしくお願いします", k.Host.Document);
    }

    [Fact]
    public static void EnterWithoutTab_CommitsOnlyWhatWasTyped()
    {
        var k = New(new FakePredictor(("よろ", "よろしくお願いします")));
        k.Type("yoro");
        k.Press(VirtualKeys.Return);
        Assert.Equal("よろ", k.Host.Document);
    }

    [Fact]
    public static void Escape_AfterTab_GoesBackToWhatWasTyped()
    {
        var k = New(new FakePredictor(("よろ", "よろしくお願いします")));
        k.Type("yoro");
        k.Press(VirtualKeys.Tab);
        k.Press(VirtualKeys.Escape);
        Assert.Equal("よろ", k.Showing);
    }

    [Fact]
    public static void Context_IsTheTextBeforeTheCaret()
    {
        var predictor = new FakePredictor();
        var k = New(predictor);
        k.Type("hai");
        k.Press(VirtualKeys.Return);
        k.Type("yoro");
        Assert.Equal(new SentenceQuery("はい", "", "よろ", "よろ"), predictor.Queries[^1]);
    }

    [Fact]
    public static void PartialRomaji_IsIgnored()
    {
        var predictor = new FakePredictor(("よ", "よろしくお願いします"));
        var k = New(predictor);
        k.Type("yo");
        k.Type("r");
        Assert.Equal("よろしくお願いします", string.Join(",", k.Host.View!.Predictions ?? []));
        // 同じ依頼なので、エンジンには頼み直さない
        Assert.Single(predictor.Queries.Distinct());
        k.Press(VirtualKeys.Tab);
        Assert.Equal("よろしくお願いします", k.Showing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public static void PartialRomaji_KeepsTheLearnedPredictions(bool live)
    {
        var history = new PhraseHistory(null);
        history.Remember("とることができる", "取ることができる");
        var k = new Keyboard(live: live, predictor: new Predictor(history, null, null));
        k.Type("toruko");
        Assert.Equal("取ることができる", string.Join(",", k.Host.View!.Predictions ?? []));
        k.Type("t");
        Assert.Equal("取ることができる", string.Join(",", k.Host.View!.Predictions ?? []));
        k.Press(VirtualKeys.Tab);
        Assert.Equal("取ることができる", k.Showing);
        k.Press(VirtualKeys.Escape);
        Assert.EndsWith("t", k.Showing);
    }

    [Fact]
    public static void LastClause_IsReplaced_AndTheClausesBeforeItStay()
    {
        var predictor = new FakePredictor(("とる", "取ることができる"));
        var k = New(predictor, live: true);
        k.Type("tanniwotoru");
        Assert.Equal("単位を取る", k.Showing);
        Assert.Equal(new SentenceQuery("", "単位を", "とる", "たんいをとる"), predictor.Queries[^1]);
        k.Press(VirtualKeys.Tab);
        Assert.Equal("単位を取ることができる", k.Showing);
    }

    [Fact]
    public static void Off_AsksNothing()
    {
        var predictor = new FakePredictor(("よろ", "よろしくお願いします"));
        var k = New(predictor);
        k.Settings.SentencePrediction = false;
        k.Type("yoro");
        Assert.Empty(predictor.Queries);
        Assert.Empty(k.Host.View!.Predictions ?? []);
    }
}
