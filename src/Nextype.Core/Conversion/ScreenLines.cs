// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using System.Text;
using System.Text.RegularExpressions;

namespace Nextype.Conversion;

/// <summary>画面に見えている文字の 1 かたまり (UI Automation の Text の要素など)。位置は画面の座標。</summary>
public readonly record struct ScreenPiece(int Left, int Top, int Bottom, string Text);

/// <summary>入力欄の上に見えている文字を、文章の予測に渡す文章にまとめる。</summary>
public static partial class ScreenLines
{
    /// <summary>文章の予測に渡す長さ。会話データでは、直前の数発言で足りた。</summary>
    public const int MaxLength = 300;

    /// <summary>
    /// 入力欄に近い (下にある) ものから maxLength 文字まで選び、上から順に並べる。同じ行のかたまりはつなげ、行が変われば改行を入れる。
    /// 時刻・日付だけのかたまり (12:34・今日 12:34) と、文字の無いもの (数字・記号だけ) は除く。
    /// </summary>
    public static string Compose(IEnumerable<ScreenPiece> pieces, int maxLength = MaxLength)
    {
        var chosen = new List<ScreenPiece>();
        var length = 0;
        foreach (var piece in pieces.Select(p => p with { Text = p.Text.Trim() }).Where(p => IsText(p.Text)).OrderByDescending(p => p.Bottom).ThenByDescending(p => p.Left))
        {
            if (length >= maxLength) break;
            var text = piece.Text;
            // 入りきらないかたまりは、入力欄に近い終わりの側を残す
            if (length + text.Length > maxLength) text = text[^(maxLength - length)..];
            chosen.Add(piece with { Text = text });
            length += text.Length;
        }
        var builder = new StringBuilder();
        ScreenPiece? previous = null;
        foreach (var piece in chosen.OrderBy(p => p.Top).ThenBy(p => p.Left))
        {
            if (previous is { } last) builder.Append(SameLine(last, piece) ? "" : "\n");
            builder.Append(piece.Text);
            previous = piece;
        }
        return builder.ToString();
    }

    /// <summary>上端がほぼ同じなら同じ行 (太字・リンクで分かれたかたまり)。</summary>
    private static bool SameLine(ScreenPiece a, ScreenPiece b) => Math.Abs(a.Top - b.Top) <= 3;

    private static bool IsText(string text) => text.Any(char.IsLetter) && !TimeLabel().IsMatch(text);

    [GeneratedRegex(@"^(今日|昨日|一昨日|Today|Yesterday)?\s*(午前|午後|at)?\s*\d{1,2}:\d{2}(\s*(AM|PM))?$|^\d{4}年\d{1,2}月\d{1,2}日.*$|^[(（](編集済み?|edited)[)）]$", RegexOptions.IgnoreCase)]
    private static partial Regex TimeLabel();
}
