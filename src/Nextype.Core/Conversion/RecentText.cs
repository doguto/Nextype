// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

namespace Nextype.Conversion;

/// <summary>
/// アプリごとの、最近 Nextype で書いた文章。チャットのように送るたびに入力欄が空になるアプリで、文章の予測の手がかりにする。
/// メモリの中だけに持ち、ファイルには書かない。
/// </summary>
internal sealed class RecentText
{
    private const int MaxMessages = 10;
    private const int MaxMessageLength = 200;
    /// <summary>入力欄の文章がこれより長ければ、それだけで手がかりになる。</summary>
    private const int EnoughLength = 200;

    private sealed class App
    {
        /// <summary>書き終えた (入力欄が空に戻った) 文章。</summary>
        public readonly List<string> Messages = [];
        /// <summary>最後に確定したときの、入力欄の文章。</summary>
        public string Current = "";
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, App> _apps = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>確定した。before は確定する前のキャレットの前の文字、after は確定した後のもの。</summary>
    public void Note(string? app, string? before, string after)
    {
        lock (_gate)
        {
            if (!_apps.TryGetValue(app ?? "", out var recent)) _apps[app ?? ""] = recent = new();
            if (IsBlank(before) && !IsBlank(recent.Current))
            {
                recent.Messages.Add(recent.Current);
                if (recent.Messages.Count > MaxMessages) recent.Messages.RemoveAt(0);
            }
            var text = after.Trim();
            recent.Current = text.Length > MaxMessageLength ? text[^MaxMessageLength..] : text;
        }
    }

    /// <summary>入力欄の文章 (before) が短ければ、前に書いた文章をその前に足す。</summary>
    public string Extend(string? app, string? before)
    {
        before ??= "";
        if (before.Length >= EnoughLength) return before;
        lock (_gate)
        {
            if (!_apps.TryGetValue(app ?? "", out var recent)) return before;
            var blank = IsBlank(before);
            IEnumerable<string> messages = blank && recent.Current.Length > 0 ? [.. recent.Messages, recent.Current] : recent.Messages;
            return string.Concat(messages.Select(m => m + "\n")) + (blank ? "" : before);
        }
    }

    /// <summary>空の入力欄で、改行や幅の無い空白だけを渡すアプリがある。</summary>
    private static bool IsBlank(string? text) => text is null || text.All(c => char.IsWhiteSpace(c) || c is '​' or '﻿');
}
