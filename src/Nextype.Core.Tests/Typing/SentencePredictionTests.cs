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

        public IReadOnlyList<SentencePhrase> Phrases { get; private set; } = [];

        public List<(string Before, string Clauses)> Learned { get; } = [];

        public void Learn(string before, IReadOnlyList<SentenceClause> clauses) => Learned.Add((before, string.Join(" ", clauses.Select(c => $"{c.Text}/{c.Reading}{(c.Predicted ? "*" : "")}"))));

        public void Forget(string text) { }

        public IReadOnlyList<SentencePrediction>? Predict(SentenceQuery query, int count, float minConfidence, IReadOnlyList<SentencePhrase> phrases, float hintConfidence = 0)
        {
            Queries.Add(query);
            Phrases = phrases;
            return [.. answers.Where(a => a.Reading == query.Reading).Take(count).Select(a => new SentencePrediction(a.Text))];
        }

        public event Action? ResultReady { add { } remove { } }
    }

    private static Keyboard New(FakePredictor predictor, bool live = false, string document = "はい。")
    {
        var k = new Keyboard(live: live, predictor: new Predictor(new PhraseHistory(null), null, null), sentencePredictor: predictor);
        k.Host.Document = document;
        return k;
    }

    [Fact]
    public static void Tab_TakesThePrediction_EnterCommitsIt()
    {
        var predictor = new FakePredictor(("よろ", "よろしくお願いします"));
        var k = New(predictor);
        k.Type("yoro");
        Assert.Equal("よろしくお願いします", k.Host.View!.Typed);
        Assert.Equal("よろ", k.Showing);
        k.Press(VirtualKeys.Tab);
        Assert.Equal("よろしくお願いします", k.Showing);
        k.Press(VirtualKeys.Return);
        Assert.Equal("はい。よろしくお願いします", k.Host.Document);
    }

    [Fact]
    public static void EnterWithoutTab_CommitsOnlyWhatWasTyped()
    {
        var k = New(new FakePredictor(("よろ", "よろしくお願いします")));
        k.Type("yoro");
        k.Press(VirtualKeys.Return);
        Assert.Equal("はい。よろ", k.Host.Document);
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
        Assert.Equal(new SentenceQuery("はい。はい", "", "よろ", "よろ"), predictor.Queries[^1]);
    }

    [Fact]
    public static void PartialRomaji_IsIgnored()
    {
        var predictor = new FakePredictor(("よ", "よろしくお願いします"));
        var k = New(predictor);
        k.Type("yo");
        k.Type("r");
        Assert.Equal("よろしくお願いします", k.Host.View!.Typed);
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
        Assert.Equal(new SentenceQuery("はい。", "単位を", "とる", "たんいをとる"), predictor.Queries[^1]);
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
        Assert.Null(k.Host.View!.Typed);
    }

    [Fact]
    public static void LearnedPhrases_AreLeftToTheEngine()
    {
        var history = new PhraseHistory(null);
        history.Remember("こんにちわきょう", "こんにちわ今日");
        var predictor = new FakePredictor();
        var k = new Keyboard(predictor: new Predictor(history, null, null), sentencePredictor: predictor);
        k.Host.Document = "はい。";
        k.Type("konn");
        // 前の文章に合うかをエンジンが決めるまで、出さない
        Assert.Null(k.Host.View!.Typed);
        Assert.Equal(new SentencePhrase("こんにちわ今日", "こんにちわきょう", 1), Assert.Single(predictor.Phrases));
    }

    [Fact]
    public static void LearnedPhrases_AreCutAtTheLastClause()
    {
        var history = new PhraseHistory(null);
        history.Remember("たんいをとることができる", "単位を取ることができる");
        history.Remember("とるこりょうり", "トルコ料理");
        var predictor = new FakePredictor(("とる", "取ることができる"));
        var k = new Keyboard(live: true, predictor: new Predictor(history, null, null), sentencePredictor: predictor);
        k.Host.Document = "はい。";
        k.Type("tanniwotoru");
        Assert.Equal(new SentencePhrase("取ることができる", "とることができる", 1), Assert.Single(predictor.Phrases));
        k.Press(VirtualKeys.Tab);
        k.Press(VirtualKeys.Return);
        // 覚えたときの形で覚え直す
        Assert.Contains(("単位を取ることができる", "たんいをとることができる", 2), history.EntriesStartingWith("たんい"));
    }

    [Fact]
    public static void Commits_AreLearnedWithTheTextBefore()
    {
        var predictor = new FakePredictor(("よろ", "よろしくお願いします"));
        var k = New(predictor);
        k.Type("hai");
        k.Press(VirtualKeys.Return);
        Assert.Equal(("はい。", "はい/はい"), predictor.Learned[^1]);
        k.Type("yoro");
        k.Press(VirtualKeys.Tab);
        k.Press(VirtualKeys.Return);
        Assert.Equal(("はい。はい", "よろしくお願いします/*"), predictor.Learned[^1]);
        k.Private = true;
        k.Type("hai");
        k.Press(VirtualKeys.Return);
        Assert.Equal(2, predictor.Learned.Count);
    }

    [Fact]
    public static void Predictions_AreShownInTheSmallRow()
    {
        var predictor = new FakePredictor(("よろ", "よろしくお願いします"));
        var k = New(predictor);
        k.Type("yoro");
        Assert.Null(k.Host.View!.Predictions);
        Assert.Equal("よろしくお願いします", k.Host.View.Typed);
        k.Press(VirtualKeys.Tab);
        Assert.Equal("よろしくお願いします", k.Showing);
        Assert.Null(k.Host.View!.Predictions);
        k.Press(VirtualKeys.Escape);
        Assert.Equal("よろ", k.Showing);
        k.Press(VirtualKeys.Tab);
        k.Press(VirtualKeys.Return);
        Assert.Equal("はい。よろしくお願いします", k.Host.Document);
    }

    [Fact]
    public static void CandidateList_OpensOnlyWithSpace()
    {
        var k = New(new FakePredictor());
        k.Type("kyou");
        k.Press(VirtualKeys.Tab);
        Assert.Empty(k.Host.View!.Candidates);
        Assert.Equal("はい。", k.Host.Document);
        k.Press(VirtualKeys.Space);
        Assert.NotEmpty(k.Host.View!.Candidates);
    }

    [Fact]
    public static void EmptyField_UsesWhatWasWrittenBefore()
    {
        var predictor = new FakePredictor();
        var k = New(predictor, document: "");
        k.Type("yoro");
        // 手がかりが何も無ければ頼まない
        Assert.Empty(predictor.Queries);
        k.Press(VirtualKeys.Return);
        // もう一度 Enter で送る
        k.Press(VirtualKeys.Return);
        k.Host.Document = "";
        k.Type("hai");
        Assert.EndsWith("よろ\n", predictor.Queries[^1].Context);
        k.Press(VirtualKeys.Return);
        k.Type("so");
        Assert.EndsWith("よろ\nはい", predictor.Queries[^1].Context);
    }

    [Fact]
    public static void PrivateField_IsNotRemembered()
    {
        var predictor = new FakePredictor();
        var k = New(predictor, document: "");
        k.Private = true;
        k.Type("yoro");
        k.Press(VirtualKeys.Return);
        k.Press(VirtualKeys.Return);
        k.Private = false;
        k.Host.Document = "";
        k.Type("hai");
        Assert.DoesNotContain(predictor.Queries, q => q.Context.Contains("よろ"));
    }

    private static Keyboard OnScreen(FakePredictor predictor, ScreenText screen, string app)
    {
        var k = new Keyboard(predictor: new Predictor(new PhraseHistory(null), null, null), sentencePredictor: predictor, screenText: screen) { App = app };
        k.Host.Document = "はい。";
        return k;
    }

    [Fact]
    public static void ScreenText_GoesBeforeTheField_InAppsThatReadTheScreen()
    {
        var predictor = new FakePredictor();
        var screen = new ScreenText();
        var wanted = new List<string>();
        screen.Wanted += wanted.Add;
        screen.Set("Discord.exe", "明日の会議どうする？");
        var k = OnScreen(predictor, screen, "Discord.exe");
        k.Type("yoro");
        Assert.Equal("明日の会議どうする？\nはい。", predictor.Queries[^1].Context);
        // 読んだばかりなので、読み直しは頼まない
        Assert.Empty(wanted);
    }

    [Fact]
    public static void ScreenText_IsNotUsed_InOtherApps()
    {
        var predictor = new FakePredictor();
        var screen = new ScreenText();
        var wanted = new List<string>();
        screen.Wanted += wanted.Add;
        screen.Set("notepad.exe", "明日の会議どうする？");
        var k = OnScreen(predictor, screen, "notepad.exe");
        k.Type("yoro");
        Assert.Equal("はい。", predictor.Queries[^1].Context);
        Assert.Empty(wanted);
    }

    [Fact]
    public static void ScreenText_IsAskedFor_OnlyOnceWhileNothingIsHeld()
    {
        var predictor = new FakePredictor();
        var screen = new ScreenText();
        var wanted = new List<string>();
        screen.Wanted += wanted.Add;
        var k = OnScreen(predictor, screen, "Discord.exe");
        k.Type("yoroshi");
        Assert.Equal(["Discord.exe"], wanted);
        Assert.Equal("はい。", predictor.Queries[^1].Context);
    }

    [Fact]
    public static void ScreenText_IsNotUsed_InPrivateFields()
    {
        var predictor = new FakePredictor();
        var screen = new ScreenText();
        screen.Set("Discord.exe", "明日の会議どうする？");
        var k = OnScreen(predictor, screen, "Discord.exe");
        k.Private = true;
        k.Type("yoro");
        Assert.DoesNotContain(predictor.Queries, q => q.Context.Contains("会議"));
    }
}
