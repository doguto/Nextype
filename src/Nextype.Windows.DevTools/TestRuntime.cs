// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

namespace Nextype.DevTools;

/// <summary>テスト用の土台。設定・学習データは一時フォルダーに置き (使っている人のデータに書かない)、プロセスを終えたら消す。</summary>
internal static class TestRuntime
{
    public static Ime.NextypeRuntime Create(Config.Settings? settings = null)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"nextype-tests-{Guid.NewGuid():N}");
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { }
        };
        var runtime = new Ime.NextypeRuntime(directory);
        if (settings is not null) runtime.Settings.Edit(_ => settings);
        return runtime;
    }
}
