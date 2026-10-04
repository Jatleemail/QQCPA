using QQCPA.MigrationTool;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace QQCPA.UITests;

/// <summary>知识库记录↔文件一致性（spec 2026-10-04 §4：双向报告，不自动补）。</summary>
public class KnowledgeConsistencyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "kcons-" + Guid.NewGuid().ToString("N"));

    public KnowledgeConsistencyTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Knowledge", "File", "ServiceSystem", "2", "68"));
        Directory.CreateDirectory(Path.Combine(_root, "Knowledge", "Share", "内部文件"));
        File.WriteAllText(Path.Combine(_root, "Knowledge", "File", "ServiceSystem", "2", "68", "a.doc"), "a");
        File.WriteAllText(Path.Combine(_root, "Knowledge", "Share", "内部文件", "证照.jpg"), "x");
    }

    [Fact(DisplayName = "TC-KC-01 记录缺文件与文件缺记录双向各报各的")]
    public void Check_ReportsBothDirections()
    {
        var records = new List<(string Name, string Path)>
        {
            ("a.doc", "/Knowledge/File/ServiceSystem/2/68"),                 // 文件在 → OK
            ("missing.txt", "/Knowledge/File/ServiceSystem/2/68"),           // 记录有文件缺
            ("证照.jpg", "/Knowledge/Share/内部文件"),                        // 文件在 → OK（大小写不敏感）
        };
        var r = KnowledgeConsistency.Check(records, _root);
        Assert.Equal(1, r.RecordsMissingFile);
        Assert.Contains("missing.txt", r.MissingFiles);
        // 两个物理文件都有记录 → 无「文件缺记录」？证照.jpg 有记录 → FilesMissingRecord == 0
        Assert.Equal(0, r.FilesMissingRecord);
    }

    [Fact(DisplayName = "TC-KC-02 物理文件无记录 → FilesMissingReported")]
    public void Check_ReportsUnrecordedFiles()
    {
        var records = new List<(string Name, string Path)>();   // 零记录
        var r = KnowledgeConsistency.Check(records, _root);
        Assert.Equal(0, r.RecordsMissingFile);
        Assert.Equal(2, r.FilesMissingRecord);
        Assert.Contains(r.UnrecordedFiles, u => u.EndsWith("a.doc"));
    }

    [Fact(DisplayName = "TC-KC-03 路径归一化：反斜杠/大小写记录也能匹配")]
    public void Check_NormalizesSeparatorsAndCase()
    {
        var records = new List<(string Name, string Path)>
        {
            ("A.DOC", "\\knowledge\\file\\servicesystem\\2\\68"),   // 大小写 + 反斜杠
        };
        var r = KnowledgeConsistency.Check(records, _root);
        Assert.Equal(0, r.RecordsMissingFile);
        Assert.Equal(1, r.FilesMissingRecord);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }
}
