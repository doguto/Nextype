// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

namespace Nextype.Conversion;

/// <summary>
/// 画面で入力欄の上に見えている文字 (チャットの相手の発言など)。文章の予測の手がかりにする。
/// アプリごとに最後に読んだものだけを、メモリの中だけに持つ。ファイル・ログには書かない。
/// 読むのは OS ごとの部分 (Windows は UI Automation) で、ここは読んだものを預かり、古くなったら読み直しを頼むだけ。
/// </summary>
internal sealed class ScreenText(TimeProvider? time = null)
{
    /// <summary>これより古ければ、使いながら読み直しを頼む。</summary>
    internal static readonly TimeSpan RefreshAfter = TimeSpan.FromSeconds(3);
    /// <summary>これより古いものは使わない (別の会話に移った後で、前の会話の文字を使わないように)。</summary>
    internal static readonly TimeSpan ExpireAfter = TimeSpan.FromMinutes(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<string, (string Text, long At)> _apps = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _asked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>このアプリの画面を読み直してほしい。入力のスレッドから呼ぶので、受け取る側は待たせない。</summary>
    public event Action<string>? Wanted;

    /// <summary>読んだ文字を預ける。空なら、そのアプリの分を消す。</summary>
    public void Set(string app, string text)
    {
        lock (_gate)
        {
            if (string.IsNullOrWhiteSpace(text)) _apps.Remove(app);
            else _apps[app] = (text, _time.GetTimestamp());
        }
    }

    /// <summary>このアプリの、預かっている文字。無い・古すぎるなら null。古くなっていれば読み直しも頼む。</summary>
    public string? Get(string app)
    {
        string? text = null;
        var ask = false;
        lock (_gate)
        {
            var now = _time.GetTimestamp();
            if (_apps.TryGetValue(app, out var held))
            {
                var age = _time.GetElapsedTime(held.At, now);
                if (age < ExpireAfter) text = held.Text;
                ask = age >= RefreshAfter;
            }
            else ask = true;
            if (ask && _asked.TryGetValue(app, out var asked) && _time.GetElapsedTime(asked, now) < RefreshAfter) ask = false;
            if (ask) _asked[app] = now;
        }
        if (ask) Wanted?.Invoke(app);
        return text;
    }
}
