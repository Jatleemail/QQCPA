using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19 §7：Proj_ChatMessage → 面板根层聊天行。</summary>
public class ProjectChatFilesTests
{
    private static ProjChatMessage M(int id, int type, string path, string sender = "张三",
        long? size = null, int? count = null, DateTime? time = null, string? name = null) => new()
    {
        MessageId = id,
        MessageType = type,
        FilePath = path,
        FileName = name ?? path,
        SenderName = sender,
        FileSize = size,
        FileCount = count,
        DateTime = time ?? new DateTime(2026, 9, 17, 10, 0, 0),
    };

    [Fact(DisplayName = "TC-PCFILE-01 文件夹消息 → 文件夹行（来源/大小/文件数/时间齐全）")]
    public void LoadRootRows_FolderMessage()
    {
        var t = new DateTime(2026, 9, 16, 8, 30, 0);
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 2, "现场照片", "张三", 12_000_000, 40, t),
        });

        var r = Assert.Single(rows);
        Assert.Equal("现场照片", r.Name);
        Assert.True(r.IsFolder);
        Assert.Equal(12_000_000, r.Size);
        Assert.Equal(40, r.FileCount);
        Assert.Equal(t, r.Time);
        Assert.Equal("张三", r.SenderName);
        Assert.Equal("现场照片", r.RelativePath);
        Assert.Equal("群聊·张三", ProjectChatFiles.SourceLabel(r.SenderName));
    }

    [Fact(DisplayName = "TC-PCFILE-02 多段文件消息 → 派生文件夹行且不额外成行")]
    public void LoadRootRows_DerivedFolder_NoExtraRow()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "Photos/a.jpg", "张三", 100),
            M(2, 1, "Photos/sub/b.jpg", "张三", 200),
        });

        var r = Assert.Single(rows);          // 绝不出现第二行
        Assert.Equal("Photos", r.Name);
        Assert.True(r.IsFolder);
        Assert.Null(r.Size);                  // 大小留给下钻后的服务端清单
        Assert.Null(r.FileCount);
        Assert.Equal("Photos", r.RelativePath);
    }

    [Fact(DisplayName = "TC-PCFILE-03 单段文件消息 → 文件行；同 FilePath 多条取 MessageId 最大")]
    public void LoadRootRows_SingleSegmentFile()
    {
        // 后一条是「重传修正」：大小与发送人都不同，胜出值因此可区分。
        // 若两条各字段相同，则换成 First() 也会通过，本条对「取 MessageId 最大」毫无约束力——
        // 真实要挡的失败是重传后仍显示旧的大小/发送人。
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "说明.docx", "李四", 20_000),
            M(7, 1, "说明.docx", "王五", 700_000, time: new DateTime(2026, 9, 18, 10, 0, 0)),
        });

        var r = Assert.Single(rows);          // 同 FilePath 仍只成一行
        Assert.Equal("说明.docx", r.Name);
        Assert.False(r.IsFolder);
        Assert.Equal(700_000, r.Size);        // 胜出的是 MessageId 更大的一条
        Assert.Equal("王五", r.SenderName);
        Assert.Equal("说明.docx", r.RelativePath);
    }

    [Fact(DisplayName = "TC-PCFILE-04 组内发送人不唯一 → SenderName 为空，来源退化为「群聊」")]
    public void LoadRootRows_MixedSenders_DegradesLabel()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "Photos/a.jpg", "张三", 100),
            M(2, 1, "Photos/b.jpg", "李四", 200),
        });

        var r = Assert.Single(rows);
        Assert.Equal("", r.SenderName);
        Assert.Equal("群聊", ProjectChatFiles.SourceLabel(r.SenderName));
    }

    [Fact(DisplayName = "TC-PCFILE-05 空/非法 FilePath 与文本消息一律跳过，不抛")]
    public void LoadRootRows_SkipsBadPathsAndText()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 0, "", "张三"),                  // 文本消息
            M(2, 1, "", "张三"),                  // 空路径
            M(3, 1, "   ", "张三"),               // 空白路径
            M(4, 2, "///", "张三"),               // 归一化后为空
            M(5, 1, "ok.txt", "张三", 1),
        });

        var r = Assert.Single(rows);
        Assert.Equal("ok.txt", r.Name);
    }

    [Fact(DisplayName = "TC-PCFILE-06 路径归一化：反斜杠与前导/尾部斜杠等价")]
    public void LoadRootRows_NormalizesBackslashes()
    {
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, @"Photos\a.jpg", "张三", 100),
            M(2, 1, "/Photos/b.jpg/", "张三", 200),
        });

        var r = Assert.Single(rows);
        Assert.Equal("Photos", r.Name);
        Assert.Equal("Photos", r.RelativePath);
    }

    [Fact(DisplayName = "TC-PCFILE-07 排序：文件夹在前、名称忽略大小写升序")]
    public void LoadRootRows_FoldersFirstThenNameAsc()
    {
        // 样本必须能分辨 Ordinal 与 OrdinalIgnoreCase：小写 "alpha" vs 大写 "Beta" 在
        // OrdinalIgnoreCase 下是 ["alpha", "Beta", …]，在 Ordinal 下是 ["Beta", "alpha", …]
        // （原样本 "beta"/"Alpha" 两者同序，比较器改回大小写敏感也照样绿）
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "zeta.txt", "张三", 1),
            M(2, 2, "alpha", "张三", 1, 1),
            M(3, 1, "alpha.txt", "张三", 1),
            M(4, 2, "Beta", "张三", 1, 1),
        });

        Assert.Equal(new[] { "alpha", "Beta", "alpha.txt", "zeta.txt" },
            rows.Select(r => r.Name).ToArray());
    }

    [Fact(DisplayName = "TC-PCFILE-08 SourceLabel：有发送人带人名，空值退化「群聊」")]
    public void SourceLabel_Rule()
    {
        Assert.Equal("群聊·张三", ProjectChatFiles.SourceLabel("张三"));
        Assert.Equal("群聊", ProjectChatFiles.SourceLabel(""));
        Assert.Equal("群聊", ProjectChatFiles.SourceLabel("   "));
    }

    [Fact(DisplayName = "TC-PCFILE-09 空白路径跳过，但真实路径的首尾空白必须保留")]
    public void LoadRootRows_KeepsRealWhitespace_DropsBlankPath()
    {
        // 真实文件夹名可含首尾空白：服务端 SanitizeRelativePath 只去空段、不裁空白，
        // 故面板行必须原样保留，否则下钻前缀（Name 拼接）与下载路径（RelativePath）
        // 都会指向服务端不存在的前缀。
        var rows = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, " Photos/a.jpg", "张三", 100),
        });

        var r = Assert.Single(rows);
        Assert.True(r.IsFolder);
        Assert.Equal(" Photos", r.Name);
        Assert.Equal(" Photos", r.RelativePath);

        // 纯空白路径归一化后仍是空白，整条跳过——不得产出名为 "   " 的行
        var none = ProjectChatFiles.LoadRootRows(new List<ProjChatMessage>
        {
            M(1, 1, "   ", "张三", 100),
        });

        Assert.Empty(none);
    }
}
