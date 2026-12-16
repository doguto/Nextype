// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

namespace Meltype.Conversion;

/// <summary>前の文章から続きを予測する依頼。</summary>
/// <param name="Context">キャレットの前の確定済みの文字。</param>
/// <param name="Before">打ちかけのうち、予測で置き換えない前の文節 (見えている文字)。</param>
/// <param name="Reading">予測で置き換える読み (最後の文節)。</param>
/// <param name="Typed">打ちかけ全体の読み。Reading で終わる。</param>
internal readonly record struct SentenceQuery(string Context, string Before, string Reading, string Typed);

/// <param name="Text">SentenceQuery.Reading を置き換える文字。</param>
internal readonly record struct SentencePrediction(string Text);

/// <summary>前の文章から続きを予測するもの。入力のスレッドから呼ぶので、待たない。</summary>
internal interface ISentencePredictor
{
    /// <summary>
    /// 今ある答えを返す。無ければ裏で頼み、答えが届いたら <see cref="ResultReady"/> で知らせる。
    /// 答えが届くまでは、前の予測どおりに打っていれば、その続きを返す。
    /// </summary>
    IReadOnlyList<SentencePrediction> Predict(SentenceQuery query, int count, float minConfidence);

    /// <summary>前の予測どおりに打っていれば、その続きを返す。新しくは頼まない (ローマ字の途中で、読みがまだ決まらないとき)。</summary>
    IReadOnlyList<SentencePrediction> Continue(SentenceQuery query);

    /// <summary>答えが届いた。ワーカーのスレッドで呼ぶ。</summary>
    event Action? ResultReady;
}
