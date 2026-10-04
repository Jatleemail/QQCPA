using QQCPA.MigrationTool;
using System;
using System.IO;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>幂等拷贝引擎（spec 2026-10-04 §4：robocopy 语义——存在且等长跳过，单文件失败不中断）。</summary>
public class MigrationCopierTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "migtest-" + Guid.NewGuid().ToString("N"));

    private string Src => Path.Combine(_root, "src");
    private string Dst => Path.Combine(_root, "dst");

    public MigrationCopierTests()
    {
        Directory.CreateDirectory(Path.Combine(Src, "sub"));
        File.WriteAllText(Path.Combine(Src, "a.txt"), "aaa");
        File.WriteAllText(Path.Combine(Src, "sub", "b.txt"), "bbbb");
    }

    [Fact(DisplayName = "TC-MC-01 首跑全拷贝（含子目录），重跑全跳过")]
    public void FirstRunCopies_SecondRunSkips()
    {
        var r1 = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(2, r1.Copied);
        Assert.Equal(0, r1.Skipped);
        Assert.True(r1.Ok);
        Assert.Equal("bbbb", File.ReadAllText(Path.Combine(Dst, "sub", "b.txt")));

        var r2 = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(0, r2.Copied);
        Assert.Equal(2, r2.Skipped);
        Assert.True(r2.Ok);
    }

    [Fact(DisplayName = "TC-MC-02 目标存在但长度不符 → 重拷（覆盖）")]
    public void SizeMismatch_Recopies()
    {
        Directory.CreateDirectory(Dst);
        File.WriteAllText(Path.Combine(Dst, "a.txt"), "short");   // 与源长度不同
        var r = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(2, r.Copied);   // a.txt 长度不符重拷 + b.txt 新拷 = 2
        Assert.Equal("aaa", File.ReadAllText(Path.Combine(Dst, "a.txt")));
    }

    [Fact(DisplayName = "TC-MC-03 源目录不存在 → 失败计数、不抛")]
    public void MissingSource_FailsGracefully()
    {
        var r = IdempotentCopier.CopyTree(Path.Combine(_root, "nope"), Dst);
        Assert.Equal(1, r.Failed);
        Assert.False(r.Ok);
        Assert.Contains(r.Failures, f => f.Contains("nope"));
    }

    [Fact(DisplayName = "TC-MC-04 单文件失败不中断：目标位置被同名文件占住时后续文件继续")]
    public void PerFileFailure_Continues()
    {
        // 预置 dst/sub 为一个【文件】，使 dst/sub/b.txt 的目录创建失败
        Directory.CreateDirectory(Dst);
        File.WriteAllText(Path.Combine(Dst, "sub"), "occupied");
        var r = IdempotentCopier.CopyTree(Src, Dst);
        Assert.Equal(1, r.Failed);
        Assert.Equal(1, r.Copied);   // a.txt 仍成功
        Assert.False(r.Ok);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}
