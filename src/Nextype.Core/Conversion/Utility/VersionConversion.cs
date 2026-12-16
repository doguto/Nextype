// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using System.Collections.Frozen;
using Nextype.Config;

namespace Nextype.Conversion.Utility;

/// <summary>
/// ばーじょん・英字の ver に、実行中の Nextype の版・フロント・Zenzai の設定 (Nextype-1.5.0 (Windows / Nextype IME、Zenzai: ON)) を出す (issue #959・#1868)。
/// 不具合の報告にそのまま貼れるように、タグの無い自己ビルドではコミット ID も付け (Nextype-1.5.0+abc1234)、
/// Windows に登録されている Nextype IME が別のビルドなら、そのことと、その Nextype IME を同梱した Nextype の版も付ける。
/// </summary>
internal sealed class VersionConversion : IUtilityConversion
{
    public UtilityCandidates? Convert(UtilityInput input) =>
        IsVersionInput(input.Reading) || (!input.Text.KanaInput && IsVersionInput(input.Text.Raw))
            ? UtilityCandidates.Rankable("version", [("version", Candidate(input.Context.Settings, input.Context.OtherTipVersion()))]) : null;

    public bool Predictable => true;

    /// <summary>版を出す入力: 読みの ばーじょん か、打った英字の ver (Ver・VER も)。</summary>
    private static bool IsVersionInput(string? typed) => typed == "ばーじょん" || "ver".Equals(typed, StringComparison.OrdinalIgnoreCase);

    internal static string Candidate(Settings settings, string? otherTipVersion) =>
        Text(ProjectInfo.WithCommit(ProjectInfo.CoreVersion), Front(settings), settings.UseZenzai, otherTipVersion);

    internal static string Text(string version, string front, bool zenzai, string? otherTipVersion) =>
        $"Nextype-{version} ({front}、Zenzai: {(zenzai ? "ON" : "OFF")}{(otherTipVersion is { } tip ? $"、Nextype IME は別の版: {tip}" : "")})";

    /// <summary>
    /// OS と入力のフロント。Windows は動かしている設定の動作モードで決まる (Nextype IME を使えなければ Nextype キーボードになっている)。
    /// Linux はプロセスのコマンドラインで決まる。macOS はフロントが 1 つなので OS だけにする。
    /// </summary>
    private static string Front(Settings settings) =>
        OperatingSystem.IsWindows() ? $"Windows / {(settings.Mode == InputMode.Tsf ? "Nextype IME" : "Nextype キーボード")}"
        : OperatingSystem.IsMacOS() ? "macOS"
        : OperatingSystem.IsLinux() ? (LinuxFront.Value is { } front ? $"Linux / {front}" : "Linux")
        : "?";

    /// <summary>
    /// Linux のフロント (IBus・fcitx5・端末)。どのフロントも Core を自分のプロセスに読み込むので、プロセスのコマンドライン
    /// (fcitx5 は fcitx5 の本体、IBus と端末は python3 で動かすスクリプト) の名前で分かる。プロセスの間は変わらないので、最初に 1 回だけ読む。
    /// 分からなければ (テストなど) null。
    /// </summary>
    private static readonly Lazy<string?> LinuxFront = new(() => LinuxFrontOf(File.ReadAllText("/proc/self/cmdline").Split('\0')));

    // コマンドラインに出るプログラムの名前 → フロントの名前
    private static readonly FrozenDictionary<string, string> LinuxFronts = new Dictionary<string, string>()
    {
        ["fcitx5"] = "fcitx5",
        ["ibus-engine-nextype"] = "IBus",
        ["nextype-tty"] = "端末",
    }.ToFrozenDictionary();

    internal static string? LinuxFrontOf(IEnumerable<string> commandLine) =>
        commandLine.Select(argument => LinuxFronts.GetValueOrDefault(Path.GetFileName(argument))).FirstOrDefault(front => front is not null);
}
