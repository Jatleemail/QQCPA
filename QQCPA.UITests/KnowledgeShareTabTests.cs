using QQCPA.Views.KnowledgeManagement;
using Xunit;

namespace QQCPA.UITests;

/// <summary>共享 Tab 的路径映射（spec 2026-10-04 §6.2：物理结构原样保留，记录 Path = / + 物理目录）。</summary>
public class KnowledgeShareTabTests
{
    [Fact(DisplayName = "TC-KST-01 根前缀与记录目录映射")]
    public void PrefixAndRecordDir()
    {
        Assert.Equal("Knowledge/Share", KnowledgeShareTab.RootPrefix);
        Assert.Equal("/Knowledge/Share", KnowledgeShareTab.RecordDirFor("Knowledge/Share"));
        Assert.Equal("/Knowledge/Share/内部文件", KnowledgeShareTab.RecordDirFor("Knowledge/Share/内部文件"));
    }
}
