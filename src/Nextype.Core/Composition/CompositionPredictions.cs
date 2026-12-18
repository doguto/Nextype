// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using Nextype.Conversion;
using Nextype.Conversion.Utility;
using Nextype.Learning;
using Nextype.Libraries.Chars;
using Nextype.Notation;
using Nextype.Rewriting;

namespace Nextype.Composition;

/// <summary>打っている間の予測変換の候補を作り、選ぶ。</summary>
internal static class CompositionPredictions
{
    /// <summary>
    /// 予測変換の候補を、今の打ちかけから作り直した入力 (作り直さなくていいなら input)。打った内容が変わったら選んでいた候補は戻す。
    /// もしかして・手動の提案があるときは、Tab をそちらに使うので出さない。direct は英数 (<see cref="CompositionState.Direct"/>) か。
    /// </summary>
    internal static CompositionInput WithPredictions(CompositionInput input, CompositionEnv env, bool direct, bool blocked)
    {
        // 出さないときは覚えない (同じ打ちかけのまま出せるようになったら、作り直す)
        if (blocked) return input.Predictions is null ? input : input with { Predictions = null };
        var key = PredictionKey(input);
        return input.Predictions?.Key == key ? input : input with { Predictions = new PredictionList(key, Limit(BuildPredictions(input, env, direct), env)) };
    }

    /// <summary>
    /// 打っている間の表示を、打ったキーを出す小さい行 1 つだけにするか。文章の予測が ON のときは、予測の候補も「もしかして」もそこに出し、
    /// 一覧は Space で変換を始めてから出す。
    /// </summary>
    internal static bool SingleRow(CompositionEnv env) => env.Settings is { PredictiveCandidates: true, SentencePrediction: true } && env.Services.SentencePredictor is not null;

    /// <summary>1 行に並べるので、多くは出さない。</summary>
    private static List<Prediction> Limit(List<Prediction> predictions, CompositionEnv env) =>
        SingleRow(env) ? [.. predictions.Take(Math.Clamp(env.Settings.SentencePredictionCount, 1, Predictor.MaxPredictions))] : predictions;

    private static List<Prediction> BuildPredictions(CompositionInput input, CompositionEnv env, bool direct)
    {
        if (!env.Settings.PredictiveCandidates || input.Text.Mode != DisplayMode.Auto) return [];
        var read = TypedText.Of(input.Text, env);
        var raw = read.Raw;
        if (env.Services.Predictor is not { } predictor) return [];
        IEnumerable<string> PredictEnglish() => Predictor.PredictEnglish(raw).Select(w => RewriteRules.Word(w, env.Rewriting).Text);
        var alphanumeric = read.IsAlphanumeric();
        // 英単語の続き (decis → decisions) は打った英字のまま、日本語の続きは入力途中の子音を除いて探す。子音を打つたびに候補が消えないようにする
        var english = alphanumeric && raw.All(char.IsAsciiLetter) ? PredictEnglish().ToList() : [];
        if (english.Count == 0 && WithoutPending(input, read) is { } settled && TypedText.Of(settled.Text, env) is var rest && !rest.IsAlphanumeric())
            (input, read, alphanumeric) = (settled, rest, false);
        var sentence = SentencePredictions(input, env, read, predictor);
        var predictions = sentence ?? [];
        void Add(IEnumerable<string> words, string before, string reading)
        {
            foreach (var word in words)
            {
                if (predictions.Count < Predictor.MaxPredictions && !predictions.Any(p => p.Text == word)) predictions.Add(new Prediction(word, before, reading));
            }
        }
        var kana = alphanumeric ? "" : read.AllKana(final: false);
        var japanese = !alphanumeric && kana.All(KanaChars.IsHiraganaOrLongMark);
        // ユーティリティ変換の、予測にも出す候補 (ver・ばーじょん → Nextype の版) を先頭にする
        Add(UtilityConversions.Predictions(Sentences.UtilityInputOf(input.Text, env, japanese ? kana : null, direct)), "", japanese ? kana : read.Raw);
        if (alphanumeric)
        {
            Add(english, "", raw);
            return predictions;
        }
        if (japanese)
        {
            foreach (var (before, reading, heads) in PredictionStarts(input, env, kana))
            {
                // 最後の文節の続きは、その文節の文字か読みで始まる候補だけ (たんいをとる → 単位をトルコ料理 のような、前とつながらない候補を出さない)
                IEnumerable<string> Connected(IEnumerable<string> words) =>
                    heads.Length == 0 ? words : words.Where(w => heads.Any(h => w.StartsWith(h, StringComparison.Ordinal)));
                // 文章の予測が使えるときは、覚えている語句も、前の文章に合うものだけがそちらから出る
                if (sentence is null) Add(Connected(predictor.PredictJapanese(reading)), before, reading);
                // 英字で書く社名・サービス名 (しゃお → Xiaomi)。日本語の予測の後ろに足す
                if (env.Settings.EnglishNamePredictions) Add(Connected(Predictor.PredictEnglishNames(reading)), before, reading);
            }
        }
        // 長い英単語は、打ち終わるまでローマ字として見えていることがある (decis → でしs)。英字だけを 4 文字以上打っていれば英単語の続きも出す
        // 文章の予測が使えるときは出さない (わたs に watapes のような、日本語を打っているときの外れが目立つ)
        if (sentence is null && raw.Length >= 4 && raw.All(char.IsAsciiLetter)) Add(PredictEnglish(), "", raw);
        return predictions;
    }

    /// <summary>
    /// 前の文章と打ちかけから予測した続き。最後の文節から後ろを置き換える (前の文節は見えているとおりに残す)。
    /// 答えは後から届く (届いたら <see cref="CompositionRefresh"/> が候補を作り直す)。
    /// 使えないときは null。
    /// </summary>
    private static List<Prediction>? SentencePredictions(CompositionInput input, CompositionEnv env, TypedText read, Predictor learned)
    {
        // 後から届く答えを受け取れないフロントでは、頼んでも出せない。カーソルの後ろに打ちかけがあるときは、続きを予測する場面ではない
        if (!env.Settings.SentencePrediction || env.Services.SentencePredictor is not { } predictor || !env.LateResults || input.Text.HasTail || read.IsAlphanumeric()) return null;
        var kana = read.AllKana(final: false);
        var preceding = env.Context().PrecedingText ?? "";
        var context = env.PrivateField ? preceding : WithScreen(env, preceding) ?? env.Services.RecentText?.Extend(env.App, preceding) ?? preceding;
        var starts = PredictionStarts(input, env, kana);
        var (before, reading, _) = starts[^1];
        if (reading.Length == 0 || !reading.All(KanaChars.IsHiraganaOrLongMark)) return null;
        var phrases = Phrases(starts, kana, learned);
        // 手がかりが何も無い予測は、ほとんど当たらない
        if (string.IsNullOrWhiteSpace(context) && before.Length == 0 && phrases.Count == 0) return [];
        var count = Math.Clamp(env.Settings.SentencePredictionCount, 1, Predictor.MaxPredictions);
        return predictor.Predict(new(context, before, reading, kana), count, Math.Clamp(env.Settings.SentencePredictionConfidence, 1, 100) / 100f, phrases, Math.Clamp(env.Settings.SentencePredictionHint, 0, 100) / 100f)
            ?.Select(p => new Prediction(p.Text, before, reading, FromSentence: true)).ToList();
    }

    /// <summary>
    /// 画面で入力欄の上に見えている文字 (チャットの相手の発言・自分が送った文) を、入力欄の文章の前に足したもの。
    /// 画面には自分が送った文も見えているので、使えるときは最近書いた文章 (RecentText) の代わりにする。使えなければ null。
    /// </summary>
    private static string? WithScreen(CompositionEnv env, string preceding) =>
        env.App is { } app && env.Settings.ReadsScreen(app) && env.Services.ScreenText?.Get(app) is { Length: > 0 } screen
            ? screen + "\n" + preceding
            : null;

    /// <summary>エンジンに渡す語句の数。多いほど遅くなる。</summary>
    private const int MaxPhrases = 3;

    /// <summary>覚えている語句のうち、打ちかけの続きになるもの。読み全体の続きも、最後の文節から後ろを置き換える形に揃える。</summary>
    private static List<SentencePhrase> Phrases(List<(string Before, string Reading, string[] Heads)> starts, string kana, Predictor learned)
    {
        var (before, reading, _) = starts[^1];
        var phrases = new List<SentencePhrase>();
        foreach (var start in starts)
        {
            foreach (var (text, whole, count) in learned.PhrasesStartingWith(start.Reading))
            {
                if (start.Before == before)
                {
                    // 前とつながらないもの (単位をトルコ料理) は除く
                    if (start.Heads.Length == 0 || start.Heads.Any(h => text.StartsWith(h, StringComparison.Ordinal))) phrases.Add(new(text, whole, count));
                }
                else if (text.Length > before.Length && text.StartsWith(before, StringComparison.Ordinal)) phrases.Add(new(text[before.Length..], whole[(kana.Length - reading.Length)..], count));
            }
        }
        return [.. phrases.OrderByDescending(p => p.Count).DistinctBy(p => p.Text).Take(MaxPhrases)];
    }

    /// <summary>入力途中の子音 (よろs の s) を除いた入力。子音が無い・子音だけ・読みの途中を直しているときは null。</summary>
    private static CompositionInput? WithoutPending(CompositionInput input, TypedText read)
    {
        var text = input.Text;
        var keys = text.Keys;
        var pending = read.Pending;
        if (pending.Length == 0 || pending.Length >= keys.Count || text.HasTail || !pending.All(char.IsAsciiLetter)) return null;
        if (string.Concat(keys.Skip(keys.Count - pending.Length).Select(k => k.Raw)) != pending) return null;
        return input with { Text = text with { Keys = keys.RemoveRange(keys.Count - pending.Length, pending.Length), Caret = null } };
    }

    /// <summary>
    /// 予測変換で続きを探す読み: 読み全体と、見えている文節の並び (<see cref="LiveConversion.AutoClauses"/>) の最後の文節。
    /// 読み全体の続きだけだと、前に確定したのと同じ語句を頭から打たないと候補が出ない。
    /// 最後の文節の続きの候補を選んだときは、前の文節は見えているとおりに残す (たんいをとる → 単位を + 取ることができる)。
    /// Heads は、最後の文節の続きの候補が始まっていないといけない文字 (文節の文字と読み)。読み全体では空
    /// </summary>
    private static List<(string Before, string Reading, string[] Heads)> PredictionStarts(CompositionInput input, CompositionEnv env, string kana)
    {
        var starts = new List<(string Before, string Reading, string[] Heads)> { ("", kana, []) };
        // ライブ変換が OFF のときは、文節に区切らずに読み全体の続きだけを探す
        if (!env.Settings.LiveConversion) return starts;
        if (LiveConversion.AutoClauses(input.Text, env, final: false) is not [_, _, ..] clauses || clauses[^1] is not TypingClause.Japanese last) return starts;
        var text = last is TypingClause.Converted converted ? converted.Text : last.Reading;
        // 見えている文字の終わりが最後の文節 (変換した文字か、変換していない読み) のときだけ。
        // 英語として見せている所があるときなどは、前に残す文字が分からないので読み全体の続きだけにする
        var display = LiveConversion.CurrentDisplay(input.Text, env, final: false);
        var shown = display.EndsWith(text, StringComparison.Ordinal) ? text : display.EndsWith(last.Reading, StringComparison.Ordinal) ? last.Reading : null;
        if (shown is not null) starts.Add((display[..^shown.Length], last.Reading, [text, last.Reading]));
        return starts;
    }

    private static string PredictionKey(CompositionInput input) => input.Text.TypedRaw + "\u0001" + input.Text.Mode;

    /// <summary>今の打ちかけの予測の候補を持つ入力 (キーをまとめて処理しているときにも、打った内容に合わせて作り直す)。</summary>
    internal static CompositionInput WithCurrentPredictions(CompositionInput input, CompositionEnv env, bool direct) => WithPredictions(input, env, direct, blocked: false);

    /// <summary>Tab で選んでいる予測の候補 (打った内容が選んだときのままのときだけ)。</summary>
    internal static Prediction? SelectedPrediction(CompositionInput input) =>
        input.Predictions is { Index: >= 0 } p && p.Index < p.Items.Count && p.Key == PredictionKey(input) ? p.Items[p.Index] : null;

    /// <summary>予測の候補を、前の文節 (見えている文字) とつなげた文字。どちらも打った句読点は無い (予測はひらがなだけの読みで出し、語句は確定した文字のまま覚えている)。</summary>
    internal static ComposedText PredictionText(Prediction prediction) =>
        ComposedText.Of(SpanKind.Japanese, prediction.Before) + ComposedText.Of(prediction.Text.All(c => c < 0x80) ? SpanKind.English : SpanKind.Japanese, prediction.Text);
}
