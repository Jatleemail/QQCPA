using System;
using QQCPA.CosMigrator;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// KeyMapper 纯函数测试：不触网、不查库（DB 查询全部用委托注入）。
/// 覆盖 Project/Project 解析、Knowledge 原样、Legacy 兜底、散置根对象与 --include-root。
/// </summary>
public class CosMigratorKeyMapperTests
{
    private const string Src = "Oldsagelight/全企新系统/Upload";
    private const string Dst = "QQCPA";

    private static bool NoProject(int _) => false;
    private static int? NoReport(int _) => null;
    private static int? NoSign(int _) => null;

    private static MigrationTarget? Map(string rel, Func<int, bool>? projectExists = null,
        Func<int, int?>? reportToProject = null, Func<int, int?>? signReportToReport = null,
        bool includeRoot = false)
        => KeyMapper.Map(Src, Dst, $"{Src}/{rel}",
            projectExists ?? NoProject, reportToProject ?? NoReport,
            signReportToReport ?? NoSign, includeRoot);

    [Fact(DisplayName = "MIG-MAP-01 Project/Base 命中项目 → ProjectFiles/{pid}/历史文件/基本信息")]
    public void Base_Hit()
    {
        var t = Map("Project/Project/Base/123/photo.jpg", projectExists: id => id == 123);

        Assert.NotNull(t);
        Assert.Equal("QQCPA/ProjectFiles/123/历史文件/基本信息/photo.jpg", t!.DestKey);
        Assert.Equal(KeyMapper.CopiedTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-02 Project/Report 命中 → 报告信息 # {rid} 子目录")]
    public void Report_Hit()
    {
        var t = Map("Project/Project/Report/555/foo.pdf",
            reportToProject: id => id == 555 ? 123 : null);

        Assert.NotNull(t);
        Assert.Equal("QQCPA/ProjectFiles/123/历史文件/报告信息 # 555/foo.pdf", t!.DestKey);
        Assert.Equal(KeyMapper.CopiedTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-03 Project/Report 解析失败 → _orphan/Report/{rid}")]
    public void Report_Unresolved_GoesOrphan()
    {
        var t = Map("Project/Project/Report/555/foo.pdf", reportToProject: _ => null);

        Assert.NotNull(t);
        Assert.Equal("QQCPA/ProjectFiles/_orphan/Report/555/foo.pdf", t!.DestKey);
        Assert.Equal(KeyMapper.OrphanTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-04 Knowledge 原样落到 destPrefix/{rel}")]
    public void Knowledge_Passthrough()
    {
        var t = Map("Knowledge/File/ServiceSystem/2/68/69/a.doc");

        Assert.NotNull(t);
        Assert.Equal("QQCPA/Knowledge/File/ServiceSystem/2/68/69/a.doc", t!.DestKey);
        Assert.Equal(KeyMapper.CopiedTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-05 其余分支（Customer 等）→ Legacy/{rel}")]
    public void OtherBranch_GoesLegacy()
    {
        var t = Map("Customer/1/2/file.txt");

        Assert.NotNull(t);
        Assert.Equal("QQCPA/Legacy/Customer/1/2/file.txt", t!.DestKey);
        Assert.Equal(KeyMapper.LegacyTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-06 散置根对象默认 report-only（不拷贝）")]
    public void RootObject_ReportOnly()
    {
        var t = Map("loose-file.pdf");

        Assert.NotNull(t);
        Assert.Null(t!.DestKey);
        Assert.Equal(KeyMapper.ReportOnly, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-07 Project 的 id 非数字 → _orphan，且不查库")]
    public void NonNumericId_GoesOrphan()
    {
        var lookupCalled = false;
        var t = Map("Project/Project/Base/abc/photo.jpg",
            projectExists: _ => { lookupCalled = true; return true; });

        Assert.NotNull(t);
        Assert.Equal("QQCPA/ProjectFiles/_orphan/Base/abc/photo.jpg", t!.DestKey);
        Assert.Equal(KeyMapper.OrphanTarget, t.Status);
        Assert.False(lookupCalled);
    }

    [Fact(DisplayName = "MIG-MAP-08 --include-root 把根对象改判 Legacy/_root/{name}")]
    public void IncludeRoot_MapsToLegacyRoot()
    {
        var t = Map("loose-file.pdf", includeRoot: true);

        Assert.NotNull(t);
        Assert.Equal("QQCPA/Legacy/_root/loose-file.pdf", t!.DestKey);
        Assert.Equal(KeyMapper.LegacyTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-09 前导零 id：命中时按解析后的数值落点")]
    public void LeadingZeroId_UsesParsedId()
    {
        var t = Map("Project/Project/Base/00123/x.bin", projectExists: _ => true);

        Assert.NotNull(t);
        Assert.Equal("QQCPA/ProjectFiles/123/历史文件/基本信息/x.bin", t!.DestKey);
    }

    [Fact(DisplayName = "MIG-MAP-10 数字 id 但解析器未命中 → _orphan 保留原始目录名")]
    public void ResolverMiss_GoesOrphanWithRawId()
    {
        var t = Map("Project/Project/Base/00123/x.bin", projectExists: _ => false);

        Assert.NotNull(t);
        Assert.Equal("QQCPA/ProjectFiles/_orphan/Base/00123/x.bin", t!.DestKey);
        Assert.Equal(KeyMapper.OrphanTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-11 ReportModification 经 SignReport→Report→Project 解析")]
    public void ReportModification_Hit()
    {
        var t = Map("Project/Project/ReportModification/77/f.pdf",
            signReportToReport: id => id == 77 ? 555 : null,
            reportToProject: id => id == 555 ? 123 : null);

        Assert.NotNull(t);
        Assert.Equal("QQCPA/ProjectFiles/123/历史文件/报告修改 # 77/f.pdf", t!.DestKey);
        Assert.Equal(KeyMapper.CopiedTarget, t.Status);
    }

    [Fact(DisplayName = "MIG-MAP-12 前缀标记对象（rel 为空）→ report-only")]
    public void PrefixMarker_ReportOnly()
    {
        var fromSlash = Map("");
        var fromExact = KeyMapper.Map(Src, Dst, Src, NoProject, NoReport, NoSign);

        Assert.NotNull(fromSlash);
        Assert.Null(fromSlash!.DestKey);
        Assert.Equal(KeyMapper.ReportOnly, fromSlash.Status);
        Assert.NotNull(fromExact);
        Assert.Null(fromExact!.DestKey);
        Assert.Equal(KeyMapper.ReportOnly, fromExact.Status);
    }

    [Fact(DisplayName = "MIG-MAP-13 前缀之外 / 空键 → report-only（防御）")]
    public void OutsidePrefix_ReportOnly()
    {
        var outside = KeyMapper.Map(Src, Dst, "Other/branch/x.txt", NoProject, NoReport, NoSign);
        var empty = KeyMapper.Map(Src, Dst, "", NoProject, NoReport, NoSign);

        Assert.Null(outside!.DestKey);
        Assert.Equal(KeyMapper.ReportOnly, outside.Status);
        Assert.Null(empty!.DestKey);
        Assert.Equal(KeyMapper.ReportOnly, empty.Status);
    }

    [Fact(DisplayName = "MIG-MAP-14 前后缀斜杠归一化")]
    public void TrailingSlashes_Normalized()
    {
        var t = KeyMapper.Map($"{Src}/", $"{Dst}/", $"{Src}/Knowledge/a.txt",
            NoProject, NoReport, NoSign);

        Assert.Equal("QQCPA/Knowledge/a.txt", t!.DestKey);
    }

    [Fact(DisplayName = "MIG-MAP-15 根对象按名字区分大小写原样保留")]
    public void RootObject_NamePreserved()
    {
        var t = Map("2023年 报表,终稿 \"x\".PDF", includeRoot: true);

        Assert.Equal("QQCPA/Legacy/_root/2023年 报表,终稿 \"x\".PDF", t!.DestKey);
    }
}
