using QQCPA.CosMigrator;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 老库引用分类（CSV DbRef 列）与路径归一化的纯函数测试：
/// 不触网、不查库，只验证与对账共用的同一套规则。
/// </summary>
public class CosMigratorDbReferenceTests
{
    [Fact(DisplayName = "MIG-DBREF-01 未引用 → none")]
    public void Unknown_ReturnsNone()
    {
        var index = new DbReferenceIndex();

        Assert.Equal(DbReferenceIndex.None, index.Describe("Oldsagelight/全企新系统/Upload/Project/Project/Base/1/a.pdf"));
        Assert.Equal(0, index.KeyCount);
    }

    [Fact(DisplayName = "MIG-DBREF-02 单表引用 → 表名")]
    public void SingleType()
    {
        var index = new DbReferenceIndex();
        index.Add("Upload/Knowledge/a.pdf", DbRecordTypes.FileManagement);

        Assert.Equal(DbRecordTypes.FileManagement, index.Describe("Upload/Knowledge/a.pdf"));
        Assert.Equal(1, index.KeyCount);
    }

    [Fact(DisplayName = "MIG-DBREF-03 多表引用 → '+' 连接且顺序稳定（与加入顺序无关）")]
    public void MultipleTypes_StableOrder()
    {
        var a = new DbReferenceIndex();
        a.Add("k", DbRecordTypes.MessageBoard);
        a.Add("k", DbRecordTypes.FileManagement);

        var b = new DbReferenceIndex();
        b.Add("k", DbRecordTypes.FileManagement);
        b.Add("k", DbRecordTypes.MessageBoard);

        var expected = $"{DbRecordTypes.FileManagement}+{DbRecordTypes.MessageBoard}";
        Assert.Equal(expected, a.Describe("k"));
        Assert.Equal(expected, b.Describe("k"));
    }

    [Fact(DisplayName = "MIG-DBREF-04 键匹配为 Ordinal（大小写敏感）")]
    public void KeyMatch_IsOrdinal()
    {
        var index = new DbReferenceIndex();
        index.Add("Upload/Knowledge/A.pdf", DbRecordTypes.FileManagement);

        Assert.Equal(DbRecordTypes.FileManagement, index.Describe("Upload/Knowledge/A.pdf"));
        Assert.Equal(DbReferenceIndex.None, index.Describe("Upload/Knowledge/a.pdf"));
    }

    [Fact(DisplayName = "MIG-DBREF-05 Add 忽略空键/空类型")]
    public void Add_IgnoresEmpty()
    {
        var index = new DbReferenceIndex();
        index.Add(null, DbRecordTypes.FileManagement);
        index.Add("", DbRecordTypes.FileManagement);
        index.Add("k", "");

        Assert.Equal(0, index.KeyCount);
        Assert.Equal(DbReferenceIndex.None, index.Describe("k"));
    }

    [Fact(DisplayName = "MIG-DBPATH-01 Normalize 去首尾斜杠/空白并折叠重复斜杠")]
    public void Normalize_TrimsAndCollapses()
    {
        Assert.Equal("Knowledge/File/ServiceSystem/2/77",
            DbPathRules.Normalize("/Knowledge/File/ServiceSystem//2/77/"));
        Assert.Equal("BBS/13015/a.png", DbPathRules.Normalize("  /BBS//13015/a.png  "));
        Assert.Equal("", DbPathRules.Normalize(null));
        Assert.Equal("", DbPathRules.Normalize("  /  "));
    }

    [Fact(DisplayName = "MIG-DBPATH-02 File_Management：Path + Name，含重复斜杠归一")]
    public void FileManagement_PathPlusName()
    {
        Assert.Equal("Knowledge/File/ServiceSystem/2/68/69/a.doc",
            DbPathRules.FileManagementRelativePath(
                "/Knowledge/File/ServiceSystem/2/68/69", null, "a.doc"));
        Assert.Equal("Knowledge/File/ServiceSystem/2/77/商务服务业务约定书.doc",
            DbPathRules.FileManagementRelativePath(
                "/Knowledge/File/ServiceSystem//2/77", null, "商务服务业务约定书.doc"));
    }

    [Fact(DisplayName = "MIG-DBPATH-03 File_Management：Path 空时用 FullPath 兜底")]
    public void FileManagement_FullPathFallback()
    {
        Assert.Equal("Knowledge/Share/x.doc",
            DbPathRules.FileManagementRelativePath(null, "/Knowledge/Share/x.doc", "ignored.doc"));
        Assert.Equal("Knowledge/Share/y.doc",
            DbPathRules.FileManagementRelativePath("  ", "Knowledge//Share/y.doc", "ignored.doc"));
    }

    [Fact(DisplayName = "MIG-DBPATH-04 File_Management：Path/FullPath 均空 → null（unmappable）")]
    public void FileManagement_BothEmpty_ReturnsNull()
    {
        Assert.Null(DbPathRules.FileManagementRelativePath(null, null, "终财务报表.pdf"));
        Assert.Null(DbPathRules.FileManagementRelativePath("", "  ", "终财务报表.pdf"));
    }

    [Fact(DisplayName = "MIG-DBPATH-05 File_Management：空 Name 只保留目录")]
    public void FileManagement_EmptyName()
    {
        Assert.Equal("Knowledge/Share", DbPathRules.FileManagementRelativePath("/Knowledge/Share/", null, ""));
    }
}
