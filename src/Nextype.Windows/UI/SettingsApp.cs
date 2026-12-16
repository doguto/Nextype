// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using System.Diagnostics;
using System.Runtime.InteropServices;
using Nextype.Config;

namespace Nextype.UI;

/// <summary>
/// 設定アプリ (src/Nextype.Settings を NativeAOT でビルドした NextypeSettings.exe)。Build-Package.ps1 が Nextype.exe と同じフォルダーに置く
/// (ポータブル版の印 Nextype.portable を同じフォルダーから見て、同じデータフォルダーを使う)。
/// </summary>
internal static class SettingsApp
{
    /// <summary>
    /// トレイのアイコンを押した: このフォルダーの設定アプリが開いていれば前に出し、無ければ起動する (押すたびに窓を増やさない)。
    /// 設定アプリは多重起動を防がないので、ここで探す。窓がまだ無い設定アプリは起動の途中なので、何もしない
    /// (起動に失敗して終わったプロセスは一覧に出ないので、次に押せば起動し直す)。
    /// </summary>
    public static void Show()
    {
        var session = Process.GetCurrentProcess().SessionId;
        var processes = Process.GetProcessesByName("NextypeSettings");
        try
        {
            var running = processes.Where(p => p.SessionId == session && WindowsAppProcesses.InThisFolder(p.Id, "NextypeSettings.exe")).ToList();
            if (running.Count == 0)
            {
                Open();
                return;
            }
            if (running.FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero)?.MainWindowHandle is not { } window) return;
            if (IsIconic(window)) ShowWindow(window, SW_RESTORE);
            SetForegroundWindow(window);
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    private const int SW_RESTORE = 9;
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    public static void Open(params string[] arguments)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "NextypeSettings.exe");
        try
        {
            var start = new ProcessStartInfo(path) { UseShellExecute = false, WorkingDirectory = AppContext.BaseDirectory };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            Process.Start(start);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException)
        {
            // Nextype.Windows だけをビルドして動かしているとき (設定アプリは別のプロジェクト)
            MessageBox.Show($"設定アプリを起動できませんでした: {ex.Message}\n\n{path}", "Nextype", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
