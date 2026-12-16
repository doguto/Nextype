// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Meltype.Conversion.Engines;

/// <summary>
/// 予測エンジン (nextoken) を別プロセスで動かし、標準入出力の 1 行 JSON でやりとりする。
/// エンジンは標準入力が閉じると終わるので、Meltype が落ちても残らない。
/// </summary>
/// <param name="enginePath">nextoken の実行ファイル。無ければ予測しない。</param>
internal sealed class SentencePredictor(string enginePath, TimeProvider? time = null) : ISentencePredictor, IDisposable
{
    private const int Protocol = 1;

    /// <summary>エンジンが動かなかったとき、もう一度起動するまでの時間。続けて失敗したら倍にしていく。</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1), MaxRetryAfter = TimeSpan.FromHours(1);

    /// <summary>打たずに済む読みがこれ未満になった予測は、打つ方が早いので出さない。エンジンの下限と揃える。</summary>
    private const int MinSaving = 2;

    private static SentenceJsonContext Json => SentenceJsonContext.Default;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly object _gate = new();
    private Session? _session;
    private bool _disposed;
    private long _stoppedAt;
    private TimeSpan _wait;

    private readonly record struct Key(SentenceQuery Query, int Count, float MinConfidence);

    /// <summary>頼んだもの (答えが届いたら Answer に移す)。</summary>
    private (int Id, Key Key) _asked;
    private (Key Key, IReadOnlyList<SentenceEngineItem> Items)? _answer;

    /// <summary>起動しているエンジン 1 つ。入力のスレッドで書き込みを待たないように、依頼は裏で書く。古い依頼の答えは要らないので、最後の 1 件だけ残す。</summary>
    private sealed class Session(Process process)
    {
        private readonly SemaphoreSlim _signal = new(0);
        private string? _pending;

        public Process Process => process;

        public void Send(string line)
        {
            // 前の依頼をまだ書いていなければ、合図は済んでいる
            if (Interlocked.Exchange(ref _pending, line) is null) _signal.Release();
        }

        /// <summary>次の依頼。エンジンが終わったら null。</summary>
        public async Task<string?> Next()
        {
            await _signal.WaitAsync().ConfigureAwait(false);
            return Interlocked.Exchange(ref _pending, null);
        }

        public void Close()
        {
            _pending = null;
            _signal.Release();
        }
    }

    public event Action? ResultReady;

    /// <summary>モデルを読み終えるまで数秒かかるので、打ち始める前に起動しておく。</summary>
    public void WarmUp()
    {
        lock (_gate) EnsureStarted();
    }

    public IReadOnlyList<SentencePrediction> Predict(SentenceQuery query, int count, float minConfidence)
    {
        var key = new Key(query, count, minConfidence);
        lock (_gate)
        {
            if (_answer is { } answer && answer.Key == key) return [.. answer.Items.Select(i => new SentencePrediction(i.Text))];
            if (_asked.Key != key && EnsureStarted() is { } session)
            {
                _asked = (_asked.Id + 1, key);
                session.Send(JsonSerializer.Serialize(new SentenceEngineRequest(_asked.Id, query.Context + query.Before, query.Reading, count, minConfidence), Json.SentenceEngineRequest));
            }
            return Remaining(query);
        }
    }

    public IReadOnlyList<SentencePrediction> Continue(SentenceQuery query)
    {
        lock (_gate) return Remaining(query);
    }

    /// <summary>
    /// 前の答えのうち、その後に打った読みとも合うもの。文節の区切りが変わっていても (きょうは → 今日は + て)、
    /// 打ちかけ全体の文字と読みで比べ、query の置き換える所に合わせて切り直す。
    /// </summary>
    private List<SentencePrediction> Remaining(SentenceQuery query)
    {
        if (_answer is not { } answer || answer.Key.Query is var old && old.Context != query.Context) return [];
        var items = new List<SentencePrediction>();
        foreach (var item in answer.Items)
        {
            var text = old.Before + item.Text;
            var reading = old.Typed[..^old.Reading.Length] + item.Reading;
            if (query.Typed.StartsWith(old.Typed, StringComparison.Ordinal) && reading.StartsWith(query.Typed, StringComparison.Ordinal) && reading.Length - query.Typed.Length >= MinSaving &&
                text.Length > query.Before.Length && text.StartsWith(query.Before, StringComparison.Ordinal)) items.Add(new(text[query.Before.Length..]));
        }
        return items;
    }

    // _gate の中で呼ぶ。使えなければ null
    private Session? EnsureStarted()
    {
        if (_session is not null) return _session;
        if (_disposed || _wait > TimeSpan.Zero && _time.GetElapsedTime(_stoppedAt) < _wait || !File.Exists(enginePath)) return null;
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(enginePath, ["serve"])
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            },
        };
        var session = _session = new(process);
        // プロセスの起動は時間がかかることがあるので、入力のスレッドでは待たない
        _ = Task.Run(() => Run(session));
        return session;
    }

    private async Task Run(Session session)
    {
        var process = session.Process;
        var answered = false;
        try
        {
            process.Start();
            if (OperatingSystem.IsWindows()) WindowsProcessJob.Bind(process.Handle);
            // 止めた後に起動し終わった
            lock (_gate) if (_disposed) process.Kill();
            // エンジンは打った文章を標準エラーに出さない (出すのは起動できない理由だけ)
            process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) Diagnostics.Log.Warn($"予測エンジン: {e.Data}"); };
            process.BeginErrorReadLine();
            var ready = await process.StandardOutput.ReadLineAsync().ConfigureAwait(false);
            if (ready is null || JsonSerializer.Deserialize(ready, Json.SentenceEngineReady)?.Protocol != Protocol) throw new InvalidDataException("予測エンジンを起動できないか、版が合いません");
            _ = Write(session);
            while (await process.StandardOutput.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                if (JsonSerializer.Deserialize(line, Json.SentenceEngineResponse) is not { } response) continue;
                answered = true;
                lock (_gate)
                {
                    // 待っている間に次を頼んでいれば、この答えはもう古い
                    if (response.Id != _asked.Id) continue;
                    _answer = (_asked.Key, response.Predictions);
                }
                ResultReady?.Invoke();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or Win32Exception or InvalidOperationException)
        {
            Diagnostics.Log.Warn($"予測エンジンを使えません: {ex.Message}");
        }
        session.Close();
        Stop(process);
        lock (_gate)
        {
            _session = null;
            // 同じ読みをもう一度頼めるようにする (id は進めたままにして、前の答えと混ざらないようにする)
            _asked = (_asked.Id, default);
            _stoppedAt = _time.GetTimestamp();
            _wait = answered || _wait == TimeSpan.Zero ? RetryAfter : TimeSpan.FromTicks(Math.Min(MaxRetryAfter.Ticks, _wait.Ticks * 2));
        }
    }

    private static async Task Write(Session session)
    {
        try
        {
            var input = session.Process.StandardInput;
            while (await session.Next().ConfigureAwait(false) is { } line)
            {
                await input.WriteAsync(line + "\n").ConfigureAwait(false);
                await input.FlushAsync().ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // エンジンが終わった (ObjectDisposedException も InvalidOperationException)。読む側 (Run) が片付ける
        }
    }

    private static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // 起動できていない・もう終わっていた
        }
        process.Dispose();
    }

    public void Dispose()
    {
        Session? session;
        lock (_gate)
        {
            _disposed = true;
            session = _session;
        }
        // 読む側 (Run) が、出力が閉じたのを見て片付ける
        try { session?.Process.Kill(); }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }
}

/// <summary>予測エンジンとのやりとり。</summary>
internal sealed record SentenceEngineRequest(int Id, string Context, string Reading, int Count, float MinConfidence);

internal sealed record SentenceEngineResponse(int Id, IReadOnlyList<SentenceEngineItem> Predictions);

/// <param name="Reading">Text の読み。途中から分からないときは、分かる所まで。</param>
internal sealed record SentenceEngineItem(string Text, string Reading, float Confidence);

internal sealed record SentenceEngineReady(int Protocol);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SentenceEngineRequest))]
[JsonSerializable(typeof(SentenceEngineResponse))]
[JsonSerializable(typeof(SentenceEngineReady))]
internal sealed partial class SentenceJsonContext : JsonSerializerContext;
