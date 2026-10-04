using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>File_Management 记录 upsert/删除（spec 2026-10-04 §6.1/§6.2）。真库探针自建自清。</summary>
[Collection("QQCPA Backend")]
public class KnowledgeFileRecordsTests
{
    private static readonly string ProbeDir = "/Knowledge/File/ServiceSystem/99999999";

    public KnowledgeFileRecordsTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-KFR-01 Upsert：插入 → 再 Upsert 更新为单行")]
    public void Upsert_InsertsThenUpdatesSingleRow()
    {
        using var db = new SageLightDbContext();
        Cleanup(db);
        try
        {
            var id1 = KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "探针.docx", 100, 1);
            var id2 = KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "探针.docx", 200, 2);
            var rows = db.FileManagements.Where(f => f.Path == ProbeDir && f.Name == "探针.docx").ToList();
            Assert.Single(rows);
            Assert.Equal(id1, id2);
            Assert.Equal(200, rows[0].FileSize);
            Assert.Equal(2, rows[0].CreateUserId);
            Assert.Null(rows[0].FullPath);
            Assert.Equal("探针", rows[0].Keyword);
            Assert.Equal("docx", rows[0].FileType);
        }
        finally { Cleanup(db); }
    }

    [Fact(DisplayName = "TC-KFR-02 DeleteFileRecord 只删精确匹配行")]
    public void DeleteFileRecord_RemovesOnlyExactMatch()
    {
        using var db = new SageLightDbContext();
        Cleanup(db);
        try
        {
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "a.txt", 1, 1);
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "b.txt", 1, 1);
            KnowledgeFileRecords.DeleteFileRecord(db, ProbeDir, "a.txt");
            var names = db.FileManagements.Where(f => f.Path == ProbeDir).Select(f => f.Name).ToList();
            Assert.Equal(new[] { "b.txt" }, names);
        }
        finally { Cleanup(db); }
    }

    [Fact(DisplayName = "TC-KFR-03 DeleteFolderRecords 连子目录一起删、不误伤兄弟")]
    public void DeleteFolderRecords_RemovesDirAndChildren()
    {
        using var db = new SageLightDbContext();
        Cleanup(db);
        try
        {
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir, "a.txt", 1, 1);
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir + "/sub", "b.txt", 1, 1);
            KnowledgeFileRecords.UpsertRecord(db, ProbeDir + "其他", "c.txt", 1, 1);   // 前缀陷阱：非子目录
            var n = KnowledgeFileRecords.DeleteFolderRecords(db, ProbeDir);
            Assert.Equal(2, n);
            var rest = db.FileManagements.Where(f => f.Path!.StartsWith(ProbeDir)).Select(f => f.Path).ToList();
            Assert.Equal(new[] { ProbeDir + "其他" }, rest);
        }
        finally { Cleanup(db); }
    }

    private static void Cleanup(SageLightDbContext db)
    {
        db.FileManagements.Where(f => f.Path != null && f.Path.StartsWith(ProbeDir)).ExecuteDelete();
        db.SaveChanges();
    }
}
