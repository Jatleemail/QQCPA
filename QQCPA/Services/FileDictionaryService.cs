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

    /// <summary>某个节点的直接子节点（列表的「文件夹行」用它）。
    /// parentId &lt;= 0 取根节点——注意根节点 ParentID 为 null 或 0，库里两种都有。</summary>
    public List<SysFileDictionary> GetChildren(int parentId)
    {
        var all = GetAll();
        return parentId <= 0
            ? all.Where(f => f.ParentId == null || f.ParentId == 0).ToList()
            : all.Where(f => f.ParentId == parentId).ToList();
    }

    /// <summary>节点显示路径（面包屑）：/服务体系/鉴证业务/验资。节点不存在则只给根。</summary>
    public string BuildDisplayPath(int id)
    {
        var all = GetAll();
        var segments = new List<string>();
        var current = all.FirstOrDefault(f => f.FileDictionaryId == id);
        var guard = 0;
        while (current != null && guard++ < 100)
        {
            segments.Insert(0, current.Name);
            if (current.ParentId == null || current.ParentId == 0)
                break;
            current = all.FirstOrDefault(f => f.FileDictionaryId == current.ParentId);
        }
        return "/" + RootName + (segments.Count == 0 ? "" : "/" + string.Join("/", segments));
    }

    /// <summary>面包屑段链（根「服务体系」在最前，FolderId=0）：渲染层用它画可点击的路径。
    /// BuildDisplayPath 只给拼好的字符串，丢了各级 ID，点不了。</summary>
    public List<(string Name, int FolderId)> BuildBreadcrumb(int id)
    {
        var all = GetAll();
        var segments = new List<(string Name, int FolderId)>();
        var current = all.FirstOrDefault(f => f.FileDictionaryId == id);
        var guard = 0;
        while (current != null && guard++ < 100)
        {
            segments.Insert(0, (current.Name, current.FileDictionaryId));
            if (current.ParentId is not > 0)
                break;
            current = all.FirstOrDefault(f => f.FileDictionaryId == current.ParentId);
        }
        segments.Insert(0, (RootName, 0));
        return segments;
    }

    /// <summary>树的根节点显示名（知识库目录树的虚拟根，与老系统 FileDictionaryConverter 的映射一致）。</summary>
    public const string RootName = "服务体系";

    /// <summary>取/建「用户目录」：**只在 FileType='Folder' 的同名同父节点里复用**。
    ///
    /// 绝不复用业务字典节点：老系统按名字跨整棵树复用，用户传一个叫「审计」的文件夹，内容就会
    /// 直接落进服务类型「审计」的物理目录，业务分类和用户内容混在一起（库里已有先例：审计
    /// 节点 #5 下面挂着一个用户建的「测试」节点）。收窄到 Folder 之后，同名也只会另建一个
    /// 用户目录，业务字典分毫不动。</summary>
    public int EnsureUserFolder(string name, int parentId)
    {
        var existing = _db.SysFileDictionaries
            .FirstOrDefault(f => f.Name == name
                              && f.FileType == FileDictionaryRules.UserFolderFileType
                              && (f.ParentId == parentId ||
                                  (parentId <= 0 && (f.ParentId == null || f.ParentId == 0))));
        return existing?.FileDictionaryId
               ?? CreateFolder(name, parentId <= 0 ? (int?)null : parentId);
    }

    /// <summary>
    /// 新建文件夹：先写库拿到 FileDictionaryID（即物理目录名），再返回新 ID。
    /// 调用方拿到 ID 后用 FileService.CreateDirectoryAsync 建对应 FTP 目录。
    /// </summary>
    public int CreateFolder(string name, int? parentId)
    {
        // 名字过长就地拦下：Sys_FileDictionary.Name 是 nvarchar(50)，超了 SQL Server 抛 8152
        // 「字符串或二进制数据将被截断」，那是一条谁也看不懂的消息（File_Management.FileType
        // 当初就是被它整批打断的）。这里给一句能照做的提示。
        // 上传时它不是致命的：FindDirectories 的名字在建节点那一步失败，只会让该子目录下的
        // 文件进 Failures 清单，整批继续（见 KnowledgeFolderUploader 的逐文件兜底）。
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("文件夹名不能为空", nameof(name));
        if (name.Length > FileDictionaryRules.NameMaxLength)
            throw new ArgumentException(
                $"文件夹名过长（{name.Length} 字，最多 {FileDictionaryRules.NameMaxLength} 字）：{name}", nameof(name));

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

    /// <summary>某节点及其全部子孙的 ID（含自身）。调用方要在删节点**之前**拿它来算物理目录路径——
    /// 节点一删，BuildFolderPath 就再也解析不出路径了。</summary>
    public List<int> GetSubtreeIds(int id)
    {
        var all = _db.SysFileDictionaries.AsNoTracking().ToList();
        var ids = new List<int>();
        CollectDescendants(id, all, ids);
        return ids;
    }

    /// <summary>
    /// 删除文件夹及其所有子目录（数据库级联）。返回被删除的全部目录 ID（含自身），
    /// 供调用方清理对应 FTP 目录。
    ///
    /// 业务字典节点（服务类型/子服务类型）拒绝删除并抛 <see cref="InvalidOperationException"/>：
    /// ProjectWindow 的服务类型/子服务类型下拉直接读这些节点，删掉一个就等于改业务字典
    /// （2026-10-09 用户明确要求「这两个类型的初始值不能删除」）。老系统没有这道闸门。
    /// </summary>
    public List<int> DeleteFolder(int id)
    {
        var all = _db.SysFileDictionaries.ToList();
        var target = all.FirstOrDefault(f => f.FileDictionaryId == id);
        if (target != null && FileDictionaryRules.IsBusinessNode(target))
            throw new InvalidOperationException(
                $"「{target.Name}」是业务字典节点（{FileDictionaryRules.ColumnTypeLabel(target)}），不能删除");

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
