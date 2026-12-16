// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

namespace Nextype.DevTools;

/// <summary>テストが使う一時フォルダー。<see cref="Dispose"/> で中身ごと消す。</summary>
internal sealed class TempDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("nextype-tests-").FullName;

    /// <summary>このフォルダーの中の name のパス (ファイルは作らない)。</summary>
    public string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>name に text を書いて、そのパスを返す。</summary>
    public string Write(string name, string text)
    {
        var path = File(name);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, text);
        return path;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
