using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.IO;
using System.Linq;

namespace QQCPA.Services;

/// <summary>知识库文件（上传 Tab + 共享 Tab）的 File_Management 记录读写（spec 2026-10-04 §6）。
/// Upsert 语义：HTTP 上传对物理文件是覆盖写，记录跟着 (Path, Name) 精确对齐，不产生重复行。
/// FullPath 留 NULL——与老 389 条一致，下载走 FileService 的 Path+Name 回退。</summary>
public static class KnowledgeFileRecords
{
    public static int UpsertRecord(SageLightDbContext db, string dir, string fileName, long size, int userId)
    {
        var norm = (dir ?? "").Replace('\\', '/');
        var existing = db.FileManagements.FirstOrDefault(f => f.Path == norm && f.Name == fileName);
        FileManagement row;
        if (existing != null)
        {
            existing.FileSize = (int)Math.Min(size, int.MaxValue);
            existing.CreateTime = DateTime.Now;
            existing.CreateUserId = userId;
            row = existing;
        }
        else
        {
            row = new FileManagement
            {
                Name = fileName,
                Path = norm,
                FileSize = (int)Math.Min(size, int.MaxValue),
                // FileType/Keyword 都比文件名窄，超长会撞 8152 截断错误，统一在 FileRecordText 收敛
                FileType = FileRecordText.FileTypeOf(fileName),
                Keyword = FileRecordText.KeywordOf(fileName),
                CreateTime = DateTime.Now,
                CreateUserId = userId
            };
            db.FileManagements.Add(row);
        }
        try
        {
            db.SaveChanges();
        }
        catch
        {
            // 保存失败的 Added/Modified 实体会**留在 ChangeTracker 上**，之后每一次 SaveChanges 都会
            // 重试它并按同样原因再抛——一个坏文件就能让整批上传从此再也存不进去（实测：第二个文件
            // Program.cs 报的是第一个 .dockerignore 的截断消息）。就地回滚这一条的状态再上抛，
            // 让调用方能继续处理后面的文件。Unchanged 会把 CurrentValues 还原成原值。
            db.Entry(row).State = existing != null ? EntityState.Unchanged : EntityState.Detached;
            throw;
        }
        return row.FileId;
    }

    public static void DeleteFileRecord(SageLightDbContext db, string dir, string fileName)
    {
        var norm = (dir ?? "").Replace('\\', '/');
        var rows = db.FileManagements.Where(f => f.Path == norm && f.Name == fileName).ToList();
        db.FileManagements.RemoveRange(rows);
        db.SaveChanges();
    }

    /// <summary>删除目录（含子目录）的全部记录。前缀匹配按「目录段」比较，不吃字符串前缀的暗亏
    /// （/x/a1 不算 /x/a 的子目录）。分隔符/大小写归一化。</summary>
    public static int DeleteFolderRecords(SageLightDbContext db, string folderDir)
    {
        var norm = (folderDir ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
        var prefix = norm + "/";
        var rows = db.FileManagements
            .AsEnumerable()
            .Where(f =>
            {
                var p = (f.Path ?? "").Replace('\\', '/').TrimEnd('/').ToLowerInvariant();
                return p == norm || p.StartsWith(prefix, StringComparison.Ordinal);
            })
            .ToList();
        db.FileManagements.RemoveRange(rows);
        db.SaveChanges();
        return rows.Count;
    }
}
