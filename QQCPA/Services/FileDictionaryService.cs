using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>
/// 知识库目录（Sys_FileDictionary）树的读写服务。
/// 对齐老系统 FileDictionaryConverter：目录的物理路径段使用 FileDictionaryID 数字，
/// Path 存父链（/Knowledge/File/ServiceSystem/{id}/...），Level 为层级深度。
/// </summary>
public class FileDictionaryService
{
    private readonly SageLightDbContext _db = new();

    /// <summary>读取全部目录节点。</summary>
    public List<SysFileDictionary> GetAll() =>
        _db.SysFileDictionaries
            .AsNoTracking()
            .OrderBy(f => f.Sort)
            .ThenBy(f => f.Name)
            .ToList();

    /// <summary>
    /// 新建文件夹：先写库拿到 FileDictionaryID（即物理目录名），再返回新 ID。
    /// 调用方拿到 ID 后用 FileService.CreateDirectoryAsync 建对应 FTP 目录。
    /// </summary>
    public int CreateFolder(string name, int? parentId)
    {
        SysFileDictionary? parent = null;
        if (parentId is > 0)
            parent = _db.SysFileDictionaries.AsNoTracking()
                .FirstOrDefault(f => f.FileDictionaryId == parentId);

        var level = (byte)((parent?.Level ?? 0) + 1);
        // 父链路径：根目录的 Path 为 FileService.KnowledgeRoot，子目录追加父 ID
        var parentPath = parent != null
            ? (parent.Path ?? FileService.KnowledgeRoot).TrimEnd('/') + "/" + parent.FileDictionaryId
            : FileService.KnowledgeRoot;

        var folder = new SysFileDictionary
        {
            Name = name,
            FileType = "Folder",
            ParentId = parentId is > 0 ? parentId : null,
            Level = level,
            Path = parentPath,
            Sort = 99,
            IsHaveSun = false,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        };

        _db.SysFileDictionaries.Add(folder);

        // 标记父节点含子节点
        if (parent != null)
        {
            var parentTracked = _db.SysFileDictionaries
                .FirstOrDefault(f => f.FileDictionaryId == parent.FileDictionaryId);
            if (parentTracked != null)
                parentTracked.IsHaveSun = true;
        }

        _db.SaveChanges();
        return folder.FileDictionaryId;
    }

    /// <summary>重命名文件夹（仅改显示名，物理目录名为 ID 不变）。</summary>
    public void RenameFolder(int id, string name)
    {
        var folder = _db.SysFileDictionaries.FirstOrDefault(f => f.FileDictionaryId == id);
        if (folder == null) return;
        folder.Name = name;
        _db.SaveChanges();
    }

    /// <summary>
    /// 删除文件夹及其所有子目录（数据库级联）。返回被删除的全部目录 ID（含自身），
    /// 供调用方清理对应 FTP 目录。
    /// </summary>
    public List<int> DeleteFolder(int id)
    {
        var all = _db.SysFileDictionaries.ToList();
        var toDelete = new List<int>();
        CollectDescendants(id, all, toDelete);

        var entities = all.Where(f => toDelete.Contains(f.FileDictionaryId)).ToList();
        _db.SysFileDictionaries.RemoveRange(entities);
        _db.SaveChanges();
        return toDelete;
    }

    private static void CollectDescendants(int id, List<SysFileDictionary> all, List<int> acc)
    {
        acc.Add(id);
        foreach (var child in all.Where(f => f.ParentId == id))
            CollectDescendants(child.FileDictionaryId, all, acc);
    }

    /// <summary>根据 ID 取目录显示名；不存在则返回 ID 字符串（对齐老系统 GetFolderByID）。</summary>
    public string GetFolderName(int id)
    {
        var folder = _db.SysFileDictionaries.AsNoTracking()
            .FirstOrDefault(f => f.FileDictionaryId == id);
        return folder?.Name ?? id.ToString();
    }
}
