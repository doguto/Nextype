// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using Nextype.Conversion;
using Nextype.Detection;
using Nextype.Dictionary;
using Nextype.Learning;

namespace Nextype.Composition;

/// <summary>
/// CompositionController が使う辞書・学習データと、設定でない外の入力。文節を作る処理が使うものは <see cref="ConversionSources"/> に置く。
/// 設定は <see cref="Config.Settings"/> を別に渡す。
/// </summary>
internal sealed record CompositionServices : ConversionSources
{
    /// <summary>候補の日本語の意味 (ウィクショナリー)。null なら英訳だけ。</summary>
    public MeaningDictionary? Meanings { get; init; }

    /// <summary>よくある書き間違い (ブレスレッド → ブレスレット) の辞書。「もしかして」に使う。null なら出さない。</summary>
    public MisspellingDictionary? Misspellings { get; init; }

    /// <summary>よく使う語の読み・付属語・活用した形 (英語で確定した語を後ろの日本語に合わせてかなに直すときの、読みが語かの判定と、学習のよく使う日本語の判定)。null なら使わない。</summary>
    public JapaneseLexicon? Lexicon { get; init; }

    /// <summary>入力欄ごとの入力モードの学習。null なら覚えない。</summary>
    public FieldModes? FieldModes { get; init; }

    /// <summary>予測変換の候補を出す元 (null なら出さない)。</summary>
    public Predictor? Predictor { get; init; }

    /// <summary>前の文章から続きを予測するもの (null なら予測しない)。</summary>
    public ISentencePredictor? SentencePredictor { get; init; }

    /// <summary>最近書いた文章 (文章の予測の手がかり)。null なら使わない。</summary>
    public RecentText? RecentText { get; init; }

    /// <summary>画面で入力欄の上に見えている文字 (文章の予測の手がかり)。null なら使わない。</summary>
    public ScreenText? ScreenText { get; init; }

    /// <summary>学習データを除いたもの (設定 Settings.LearningEnabled が OFF のとき)。学習データを足したら、ここでも除く。</summary>
    public CompositionServices WithoutLearning() => this with { History = null, TranslationHistory = null, UtilityFormats = null, Languages = null, FieldModes = null, RecentText = null, ScreenText = null, Predictor = Predictor?.WithoutLearning() };
}
