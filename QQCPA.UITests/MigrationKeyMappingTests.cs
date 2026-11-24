using System;
using Xunit;

namespace QQCPA.UITests;

/// <summary>迁移键推算：老系统 COS 源键相对路径 → QQCPA/ 目标键（spec 2026-11-22 §COS 键布局）。
/// 纯函数直测，项目目录解析复用 ProjectPathResolver（注入委托，不碰 DB）。</summary>
public class MigrationKeyMappingTests
{
    private static readonly Func<int, bool> Exists = _ => true;
    private static readonly Func<int, int?> NotFound = _ => null;

    [Fact(DisplayName = "TC-MKM-01 Base 命中：落项目目录/历史文件/基本信息（中文文件名）")]
    public void BaseHit_MapsToProjectHistoryFolder()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Project/Project/Base/47834/合同扫描件.pdf", Exists, NotFound, NotFound);

        Assert.Equal("QQCPA/ProjectFiles/47834/历史文件/基本信息/合同扫描件.pdf", key);
    }

    [Fact(DisplayName = "TC-MKM-02 Base 命中：保留子目录层级（中文路径）")]
    public void BaseHit_PreservesSubDirectories()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Project/Project/Base/47834/投标资料/技术方案.docx", Exists, NotFound, NotFound);

        Assert.Equal("QQCPA/ProjectFiles/47834/历史文件/基本信息/投标资料/技术方案.docx", key);
    }

    [Fact(DisplayName = "TC-MKM-03 Report 命中：分类目录带「报告信息 # {报告ID}」")]
    public void ReportHit_AppendsReportIdToCategoryFolder()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Project/Project/Report/53696/报告正文.docx",
            Exists, rid => rid == 53696 ? 48954 : null, NotFound);

        Assert.Equal("QQCPA/ProjectFiles/48954/历史文件/报告信息 # 53696/报告正文.docx", key);
    }

    [Fact(DisplayName = "TC-MKM-04 ReportModification 命中：签报→报告→项目两跳（报告修改 # {签报ID}）")]
    public void ReportModificationHit_ResolvesTwoHops()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Project/Project/ReportModification/2333/批注版.pdf",
            Exists,
            reportId => reportId == 14406 ? 48954 : null,
            signReportId => signReportId == 2333 ? 14406 : null);

        Assert.Equal("QQCPA/ProjectFiles/48954/历史文件/报告修改 # 2333/批注版.pdf", key);
    }

    [Fact(DisplayName = "TC-MKM-05 Report 解析失败 → 落 _orphan（中文文件名）")]
    public void ReportUnresolvable_FallsToOrphan()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Project/Project/Report/99999/扫描件.pdf", Exists, NotFound, NotFound);

        Assert.Equal("QQCPA/ProjectFiles/_orphan/Report/99999/扫描件.pdf", key);
    }

    [Fact(DisplayName = "TC-MKM-06 id 非数字 → 落 _orphan（保留原目录名）")]
    public void NonNumericId_FallsToOrphan()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Project/Project/Base/abc/文件.pdf", Exists, NotFound, NotFound);

        Assert.Equal("QQCPA/ProjectFiles/_orphan/Base/abc/文件.pdf", key);
    }

    [Fact(DisplayName = "TC-MKM-07 Knowledge 分支：原样挂到 QQCPA/ 下（中文路径）")]
    public void KnowledgeBranch_KeepsRelativeTree()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Knowledge/File/ServiceSystem/项目资料/操作手册.pdf", Exists, NotFound, NotFound);

        Assert.Equal("QQCPA/Knowledge/File/ServiceSystem/项目资料/操作手册.pdf", key);
    }

    [Fact(DisplayName = "TC-MKM-08 其他顶层分支 → Legacy 原样暂存（中文文件名）")]
    public void UnknownBranch_FallsToLegacy()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Finance/Invoice/75809/发票扫描件.pdf", Exists, NotFound, NotFound);

        Assert.Equal("QQCPA/Legacy/Finance/Invoice/75809/发票扫描件.pdf", key);
    }

    [Fact(DisplayName = "TC-MKM-09 目录标记键（尾斜杠）保留尾部层级与斜杠")]
    public void DirectoryMarkerKey_PreservesTrailingSlash()
    {
        var key = MigrationKeyMapping.ExpectedDestKey(
            "Project/Project/Base/47834/投标资料/", Exists, NotFound, NotFound);

        Assert.Equal("QQCPA/ProjectFiles/47834/历史文件/基本信息/投标资料/", key);
    }

    [Fact(DisplayName = "TC-MKM-10 散置根对象（rel 无 /）→ null（report-only，不误报 missing）")]
    public void RootObjectWithNoSlash_ReturnsNull()
    {
        Assert.Null(MigrationKeyMapping.ExpectedDestKey(
            "散置文件.doc", Exists, NotFound, NotFound));
        Assert.Null(MigrationKeyMapping.ExpectedDestKey(
            "README.TXT", Exists, NotFound, NotFound));
    }
}
