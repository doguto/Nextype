// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using System.Collections.Concurrent;
using Nextype.Conversion;

namespace Nextype.Composition;

/// <summary>
/// 文章の予測の手がかりに、入力欄の上に見えている文字 (チャットの相手の発言など) を UI Automation で読む。
/// ウィンドウの要素を全部読むので 100〜200ms かかる (Discord)。フォーカスを調べるスレッド (<see cref="FocusInspector"/>) で読むと
/// 変換ボックスを出すかの判定が遅れるので、専用のスレッドで読む。読んだ文字は渡すだけで、ログにもファイルにも書かない。
/// </summary>
internal sealed class ScreenReader : IDisposable
{
    private readonly BlockingCollection<string> _requests = new();
    private readonly ConcurrentDictionary<string, byte> _queued = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action<string, string> _deliver;
    private readonly Func<(IntPtr Window, string App)> _foreground;
    private readonly Thread _thread;
    private UiAutomation? _automation;
    private bool _unavailable;
    private string _failure = "";

    /// <param name="deliver">読んだ文字を渡す (アプリ, 文字)。読めなかったら空の文字を渡す。</param>
    /// <param name="foreground">前面のウィンドウと、そのプロセス名。</param>
    public ScreenReader(Action<string, string> deliver, Func<(IntPtr Window, string App)> foreground)
    {
        _deliver = deliver;
        _foreground = foreground;
        _thread = new Thread(Run) { IsBackground = true, Name = "Nextype screen reader" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    /// <summary>このアプリの画面を読む (待たない)。まだ読んでいない頼みがあれば、まとめて 1 回にする。</summary>
    public void Request(string app)
    {
        if (_requests.IsAddingCompleted || !_queued.TryAdd(app, 0)) return;
        try { _requests.Add(app); }
        catch (InvalidOperationException) { }
    }

    private void Run()
    {
        foreach (var app in _requests.GetConsumingEnumerable())
        {
            _queued.TryRemove(app, out _);
            var (window, front) = _foreground();
            // 頼んだ後で別のアプリに移っていたら読まない (別のアプリの文字を、頼んだアプリの分として渡さない)
            if (!string.Equals(front, app, StringComparison.OrdinalIgnoreCase)) continue;
            var failure = "";
            var text = "";
            try
            {
                if (Automation() is not { } automation) failure = "UI Automation を使えない";
                else if (automation.PiecesAbove(window) is not { } pieces) failure = "入力欄が無いか、位置が分からない";
                else text = ScreenLines.Compose(pieces);
            }
            catch (Exception ex)
            {
                failure = ex.GetType().Name;
            }
            _deliver(app, text);
            // 読めない理由だけを、変わったときに書く (読んだ文字は書かない)
            if (Interlocked.Exchange(ref _failure, failure) != failure)
                Diagnostics.Log.Decision(failure.Length > 0 ? $"文章の予測: {app} の画面の文字を読めません ({failure})" : $"文章の予測: {app} の画面の文字を読めるようになりました");
        }
    }

    /// <summary>UI Automation はこのスレッド (MTA) で作り、このスレッドからだけ使う。</summary>
    private UiAutomation? Automation()
    {
        if (_automation is not null || _unavailable) return _automation;
        try
        {
            _automation = new UiAutomation();
        }
        catch (Exception)
        {
            _unavailable = true;
        }
        return _automation;
    }

    public void Dispose()
    {
        _requests.CompleteAdding();
    }
}
