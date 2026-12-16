// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

namespace Nextype.Config;

/// <summary>
/// 設定アプリから、動いている Nextype.exe に出してもらう画面・操作 (Nextype.exe --open &lt;名前&gt;)。
/// ログ・直した誤判定・更新の状態は Nextype.exe のメモリにあり、別のプロセスの設定アプリからは読めない。
/// </summary>
public enum AppWindow
{
    Guide,
    Report,
    Corrections,
    Log,
    ReleaseNotes,
    CheckForUpdate,
}
