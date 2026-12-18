// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Meltype Contributors

using Microsoft.Extensions.Time.Testing;
using Nextype.Conversion;

namespace Nextype.Tests;

public static class ScreenTextTests
{
    [Fact]
    public static void Compose_TakesTheNearestPieces_InReadingOrder()
    {
        ScreenPiece[] pieces =
        [
            new(0, 100, 120, "たろう"),
            new(0, 120, 140, "明日の会議どうする？"),
            new(0, 160, 180, "はなこ"),
            new(0, 180, 200, "10時からでお願いします"),
        ];
        Assert.Equal("たろう\n明日の会議どうする？\nはなこ\n10時からでお願いします", ScreenLines.Compose(pieces));
        // 入りきらなければ、入力欄に近い (下の) ものを残し、切れるかたまりは終わりの側を残す
        Assert.Equal("どうする？\nはなこ\n10時からでお願いします", ScreenLines.Compose(pieces, 20));
    }

    [Fact]
    public static void Compose_JoinsPiecesOnTheSameLine_AndDropsTimes()
    {
        ScreenPiece[] pieces =
        [
            new(0, 100, 120, "たろう"),
            new(60, 101, 120, "今日 12:34"),
            new(0, 120, 140, "これ"),
            new(40, 120, 140, "README"),
            new(110, 120, 140, "見て"),
            new(0, 140, 160, "(編集済)"),
            new(0, 160, 180, "2026/12/18 12:35"),
            new(0, 180, 200, "  "),
        ];
        Assert.Equal("たろう\nこれREADME見て", ScreenLines.Compose(pieces));
    }

    [Fact]
    public static void Held_IsUsed_UntilItExpires_AndAskedFor_WhenOld()
    {
        var time = new FakeTimeProvider();
        var screen = new ScreenText(time);
        var wanted = new List<string>();
        screen.Wanted += wanted.Add;
        screen.Set("Discord.exe", "明日の会議");
        Assert.Equal("明日の会議", screen.Get("discord.exe"));
        Assert.Empty(wanted);
        time.Advance(ScreenText.RefreshAfter);
        Assert.Equal("明日の会議", screen.Get("Discord.exe"));
        // 頼んだばかりなら、もう一度は頼まない
        Assert.Equal("明日の会議", screen.Get("Discord.exe"));
        Assert.Equal(["Discord.exe"], wanted);
        time.Advance(ScreenText.ExpireAfter);
        Assert.Null(screen.Get("Discord.exe"));
        screen.Set("Discord.exe", " ");
        Assert.Null(screen.Get("Discord.exe"));
    }
}
