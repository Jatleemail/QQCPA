using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>清单派生纯函数直测（spec 2026-09-16 §8，无服务端/数据库依赖）。</summary>
public class FolderLevelBuilderTests
{
    private static readonly DateTime T1 = new(2026, 9, 15, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime T2 = new(2026, 9, 16, 9, 0, 0, DateTimeKind.Utc);

    private static ChatFolderFileItem F(string path, long size, DateTime? mtime = null) => new(path, size, mtime);

    [Fact(DisplayName = "TC-PFLVL-01 根层：首段折叠为文件夹（聚合大小/计数/最新 mtime），本层文件平铺，文件夹排前")]
    public void Build_RootLevel_FoldersFirst()
    {
        var files = new List<ChatFolderFileItem>
        {
            F("doc.txt", 10, T1),
            F("Alpha/a.txt", 100, T1),
            F("Alpha/sub/b.txt", 50, T2),
            F("beta/c.txt", 7),
        };
        var level = FolderLevelBuilder.Build(files, "");

        Assert.Equal(3, level.Count);
        Assert.Equal(new[] { "Alpha", "beta", "doc.txt" }, level.Select(e => e.Name).ToArray());
        var alpha = level[0];
        Assert.True(alpha.IsFolder);
        Assert.Equal(150, alpha.Size);
        Assert.Equal(2, alpha.FileCount);
        Assert.Equal(T2, alpha.Mtime);      // 子树最新
        Assert.Equal("Alpha", alpha.RelativePath);
        Assert.False(level[2].IsFolder);
        Assert.Null(level[1].Mtime);   // beta 子树全无 mtime → 聚合为 null
    }

    [Fact(DisplayName = "TC-PFLVL-02 下钻一层：前缀剥掉，剩余首段再折叠")]
    public void Build_NestedLevel()
    {
        var files = new List<ChatFolderFileItem>
        {
            F("a.txt", 100, T1),        // 根层文件，界外（无斜杠前缀不匹配）→ 剔除
            F("Alpha/sub/b.txt", 50, T2),
            F("Alpha/sub/deep/c.txt", 20),
            F("Alpha/top.txt", 5, T1),
        };
        var level = FolderLevelBuilder.Build(files, "Alpha");

        Assert.Equal(2, level.Count);
        Assert.Equal(new[] { "sub", "top.txt" }, level.Select(e => e.Name).ToArray());
        var sub = level[0];
        Assert.True(sub.IsFolder);
        Assert.Equal(70, sub.Size);
        Assert.Equal(2, sub.FileCount);
        Assert.Equal("Alpha/sub", sub.RelativePath);
        Assert.Equal(5, level[1].Size);
        Assert.Equal("Alpha/top.txt", level[1].RelativePath);
    }

    [Fact(DisplayName = "TC-PFLVL-03 反斜杠/尾斜杠前缀归一，界外路径剔除")]
    public void Build_PrefixNormalization_AndForeignPathsSkipped()
    {
        var files = new List<ChatFolderFileItem>
        {
            F("Alpha\\a.txt", 1),
            F("Other/x.txt", 2),
        };
        var level = FolderLevelBuilder.Build(files, "alpha/");

        Assert.Single(level);
        Assert.Equal("a.txt", level[0].Name);
    }

    [Fact(DisplayName = "TC-PFLVL-04 CombineRelative：根层裸名、子层拼前缀")]
    public void CombineRelative_Composes()
    {
        Assert.Equal("a.txt", FolderLevelBuilder.CombineRelative("", "a.txt"));
        Assert.Equal("Alpha/sub/a.txt", FolderLevelBuilder.CombineRelative("Alpha/sub", "a.txt"));
    }
}
