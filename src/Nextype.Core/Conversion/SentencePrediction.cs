// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

namespace Nextype.Conversion;

/// <summary>前の文章から続きを予測する依頼。</summary>
/// <param name="Context">キャレットの前の確定済みの文字。</param>
/// <param name="Before">打ちかけのうち、予測で置き換えない前の文節 (見えている文字)。</param>
/// <param name="Reading">予測で置き換える読み (最後の文節)。</param>
/// <param name="Typed">打ちかけ全体の読み。Reading で終わる。</param>
internal readonly record struct SentenceQuery(string Context, string Before, string Reading, string Typed);

/// <param name="Text">SentenceQuery.Reading を置き換える文字。</param>
/// <param name="Hint">確信度が下限に届かないので、控えめに出すもの。</param>
internal readonly record struct SentencePrediction(string Text, bool Hint = false);

/// <summary>これまでに確定した語句のうち、打ちかけの続きになるもの。</summary>
/// <param name="Text">SentenceQuery.Reading を置き換える文字。</param>
/// <param name="Reading">Text の読み。SentenceQuery.Reading で始まる。</param>
/// <param name="Count">確定した回数。</param>
internal readonly record struct SentencePhrase(string Text, string Reading, int Count);

/// <summary>確定した文節。</summary>
/// <param name="Reading">読み (ひらがな)。英単語など、分からなければ空。</param>
/// <param name="Predicted">予測の候補をそのまま確定したもの。読みはエンジンが知っている。</param>
internal readonly record struct SentenceClause(string Text, string Reading, bool Predicted = false);

/// <summary>前の文章から続きを予測するもの。入力のスレッドから呼ぶので、待たない。</summary>
internal interface ISentencePredictor
{
    /// <summary>
    /// 今ある答えを返す。無ければ裏で頼み、答えが届いたら <see cref="ResultReady"/> で知らせる。
    /// 答えが届くまでは、前の予測どおりに打っていれば、その続きを返す。予測できないとき (エンジンが無い・落ちた) は null。
    /// </summary>
    /// <param name="phrases">前の文章に合えば、候補に加える語句。</param>
    /// <param name="hintConfidence">minConfidence に届く候補が無いとき、一番確かな 1 つがこれに届けば、控えめに出すもの (Hint) として返す。0 なら返さない。</param>
    IReadOnlyList<SentencePrediction>? Predict(SentenceQuery query, int count, float minConfidence, IReadOnlyList<SentencePhrase> phrases, float hintConfidence = 0);

    /// <summary>確定した文章を覚える。</summary>
    /// <param name="before">確定する前の、カーソルの前の文章。</param>
    void Learn(string before, IReadOnlyList<SentenceClause> clauses);

    /// <summary>この語句を使った記録と、今ある答えを忘れる。</summary>
    void Forget(string text);

    /// <summary>答えが届いた。ワーカーのスレッドで呼ぶ。</summary>
    event Action? ResultReady;
}
