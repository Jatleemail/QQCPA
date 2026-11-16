using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>服务类型管理返回的节点快照（脱离 DbContext，供页面/测试安全使用）。</summary>
public sealed class ServiceTypeNode
{
    public int Id { get; init; }
    public string FileType { get; init; }
    public string Name { get; init; }
    public int? ParentId { get; init; }
    public byte Level { get; init; }          // Level 为空的历史节点按父链推算
    public short? Sort { get; init; }
    public string Path { get; init; }
    public DateTime? CreateTime { get; init; }
    public int? CreateUserId { get; init; }
    public bool IsLegacy { get; init; }
}

public sealed class ServiceTypeReferenceCounts
{
    public int Projects { get; init; }
    public int Reports { get; init; }
    public int NumberRules { get; init; }
    public int FlowFormTypes { get; init; }
    public int KnowledgeFiles { get; init; }
    public int Total => Projects + Reports + NumberRules + FlowFormTypes + KnowledgeFiles;
    public bool Any => Total > 0;
}

public sealed class ServiceTypeDeleteCheck
{
    public bool CanDelete { get; init; }
    public string Reason { get; init; }
}

/// <summary>
/// 服务类型 / 子服务类型（系统管理 008013）的读写服务。
///
/// 数据源只有一个：<see cref="SysFileDictionary"/> 中 FileType='ServiceSystem' 的节点。
///   Level 1 = 业务大类（只读）、Level 2 = 服务类型、Level 3+ = 子服务类型。
/// 服务层只做数据与业务校验，不做权限判断（权限由页面按模块 008013 把关）。
///
/// 上下文生命周期：每个公共方法内部新建短命 <see cref="SageLightDbContext"/>。
/// 不用长生命周期字段上下文——页面/测试另开上下文修改 Path 后，长命上下文会沿用跟踪缓存里的旧实体。
/// </summary>
public sealed class ServiceTypeService
{
    /// <summary>业务树虚拟根名（与知识库目录树 `FileDictionaryService.RootName` 一致）。</summary>
    private const string RootName = "服务体系";

    /// <summary>父链/子孙遍历的防环上限。</summary>
    private const int MaxDepth = 10;

    // ============================ 查询 ============================

    /// <summary>全部业务节点（FileType='ServiceSystem'），按有效层级、Sort、Name 排序。</summary>
    public List<ServiceTypeNode> GetAll()
    {
        using var db = new SageLightDbContext();
        var all = db.SysFileDictionaries.AsNoTracking().ToList();
        var map = all.ToDictionary(f => f.FileDictionaryId);

        return all
            .Where(FileDictionaryRules.IsBusinessNode)
            .Select(f => Map(f, map))
            .OrderBy(n => n.Level)
            .ThenBy(n => n.Sort ?? short.MaxValue)
            .ThenBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>按 ID 取单个业务节点；不存在或不是业务节点时返回 null。</summary>
    public ServiceTypeNode Get(int id)
    {
        using var db = new SageLightDbContext();
        var all = db.SysFileDictionaries.AsNoTracking().ToList();
        var row = all.FirstOrDefault(f => f.FileDictionaryId == id);
        if (row == null || !FileDictionaryRules.IsBusinessNode(row))
            return null;

        var map = all.ToDictionary(f => f.FileDictionaryId);
        return Map(row, map);
    }

    // ============================ 新增 ============================

    /// <summary>
    /// 新增服务类型（父级必须是 Level 1 业务大类）或子服务类型（父级必须是 Level 2 服务类型）。
    /// 返回新节点 ID；校验失败抛 <see cref="ArgumentException"/>。
    /// </summary>
    public int Create(int parentId, string name, short? sort = null)
    {
        using var db = new SageLightDbContext();
        var all = db.SysFileDictionaries.ToList();

        var parent = all.FirstOrDefault(f => f.FileDictionaryId == parentId);
        if (parent == null || !FileDictionaryRules.IsBusinessNode(parent))
            throw new ArgumentException("父级不存在或不是服务类型节点");

        var map = all.ToDictionary(f => f.FileDictionaryId);
        var parentLevel = EffectiveLevel(parent, map);
        if (parentLevel != 1 && parentLevel != 2)
            throw new ArgumentException("新增只能挂在业务大类或服务类型下");

        var normalized = NormalizeName(name);
        if (IsNameTaken(all, parentId, normalized))
            throw new ArgumentException($"同级已存在名称「{normalized}」");

        var node = new SysFileDictionary
        {
            FileType = FileDictionaryRules.BusinessFileType,
            Name = normalized,
            ParentId = parentId,
            Level = (byte)(parentLevel + 1),
            Sort = sort ?? NextSort(all, parentId),
            IsHaveSun = false,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId
        };

        // 父链中任一 Path 为空都不影响：按根 → 父链名称重新拼，而不是沿用旧 Path。
        node.Path = BuildPathFromNames(node, all);

        db.SysFileDictionaries.Add(node);
        parent.IsHaveSun = true;
        db.SaveChanges();
        return node.FileDictionaryId;
    }

    // ============================ 修改 ============================

    /// <summary>
    /// 改名 / 改排序。Level 1 业务大类只读；名称校验与同级重名规则同 <see cref="Create"/>。
    ///
    /// 改名时同步子树 Path（库里存在 Path 为空、父子前缀不一致的历史数据，不能假设旧前缀匹配）：
    /// 业务子孙按「根 → 父链名称」重建；用户目录子孙只把旧业务前缀替换为新前缀（保留 <c>\{id}</c> 后缀）。
    /// </summary>
    public void Update(int id, string name, short? sort = null)
    {
        using var db = new SageLightDbContext();
        var all = db.SysFileDictionaries.ToList();

        var target = all.FirstOrDefault(f => f.FileDictionaryId == id);
        if (target == null || !FileDictionaryRules.IsBusinessNode(target))
            throw new InvalidOperationException("节点不存在或不是业务字典节点");

        var map = all.ToDictionary(f => f.FileDictionaryId);
        if (EffectiveLevel(target, map) == 1)
            throw new InvalidOperationException("一级业务大类只读");

        var normalized = NormalizeName(name);
        if (IsNameTaken(all, target.ParentId ?? 0, normalized, id))
            throw new ArgumentException($"同级已存在名称「{normalized}」");

        var oldName = target.Name;
        target.Name = normalized;
        target.Sort = sort;

        if (!string.Equals(oldName, normalized, StringComparison.Ordinal))
        {
            var oldPath = target.Path;
            var newPath = BuildPathFromNames(target, all);   // 名称已更新
            target.Path = newPath;
            foreach (var d in CollectDescendants(target.FileDictionaryId, all))
            {
                if (FileDictionaryRules.IsBusinessNode(d))
                    d.Path = BuildPathFromNames(d, all);
                else if (!string.IsNullOrEmpty(oldPath) && !string.IsNullOrEmpty(d.Path) &&
                         d.Path.StartsWith(oldPath, StringComparison.OrdinalIgnoreCase))
                    d.Path = newPath + d.Path.Substring(oldPath.Length);
            }
        }

        db.SaveChanges();
    }

    // ============================ 删除与引用统计 ============================

    /// <summary>
    /// 统计节点被业务数据与知识库文件引用的条目数（项目含子服务类型列，报告含子服务类型列）。
    /// 知识库文件按节点对应的物理目录（<see cref="FileService.BuildFolderPath"/>）前缀匹配，
    /// 同时兼容 '/' 与 '\' 两种历史写法。
    /// </summary>
    public ServiceTypeReferenceCounts CountReferences(int id)
    {
        using var db = new SageLightDbContext();
        var dir = new FileService().BuildFolderPath(id).Replace('\\', '/').TrimEnd('/');
        var back = dir.Replace('/', '\\');

        return new ServiceTypeReferenceCounts
        {
            Projects = db.ProjBaseInfos.Count(p => p.ServiceTypeId == id || p.SubServiceTypeId == id),
            Reports = db.ProjReportInfos.Count(r => r.SunServiceTypeId == id),
            NumberRules = db.ProjNumberRules.Count(r => r.ServiceTypeId == id),
            FlowFormTypes = db.FlowFormTypes.Count(f => f.ServiceTypeId == id),
            KnowledgeFiles = db.FileManagements.Count(f =>
                f.Path == dir || f.Path.StartsWith(dir + "/") ||
                f.Path == back || f.Path.StartsWith(back + "\\"))
        };
    }

    /// <summary>
    /// 删除前的守卫检查，按「不存在/非业务节点 → 初始数据 → 一级业务大类 → 有子节点 → 业务引用 → 知识库文件」
    /// 顺序返回第一个不通过的原因；全部通过时 <c>CanDelete=true</c>、<c>Reason=""</c>。
    /// 初始数据的判定在前，因此历史 Level 1 节点仍报「初始数据」而不是「一级业务大类只读」。
    /// </summary>
    public ServiceTypeDeleteCheck CanDelete(int id)
    {
        using var db = new SageLightDbContext();
        var all = db.SysFileDictionaries.AsNoTracking().ToList();

        var target = all.FirstOrDefault(f => f.FileDictionaryId == id);
        if (target == null || !FileDictionaryRules.IsBusinessNode(target))
            return Fail("节点不存在或不是业务字典节点");

        if (FileDictionaryRules.IsLegacyBusinessNode(target))
            return Fail($"「{target.Name}」是初始数据，不能删除");

        // 一级业务大类与 Update 一致，一律只读（正常初始数据会先命中上面的初始数据检查）。
        var map = all.ToDictionary(f => f.FileDictionaryId);
        if (EffectiveLevel(target, map) == 1)
            return Fail("一级业务大类只读");

        // 任意子节点（包括用户 Folder）都先拦下，避免删出孤儿。
        var childCount = all.Count(f => f.ParentId == id);
        if (childCount > 0)
            return Fail($"「{target.Name}」下还有 {childCount} 个子节点，请先删除子节点");

        var counts = CountReferences(id);
        var businessRefs = counts.Projects + counts.Reports + counts.NumberRules + counts.FlowFormTypes;
        if (businessRefs > 0)
            return Fail($"「{target.Name}」已被引用（项目 {counts.Projects}、报告 {counts.Reports}、" +
                        $"编号规则 {counts.NumberRules}、流程表单 {counts.FlowFormTypes}），不能删除");

        if (counts.KnowledgeFiles > 0)
            return Fail($"「{target.Name}」下还有 {counts.KnowledgeFiles} 个知识库文件，不能删除");

        return new ServiceTypeDeleteCheck { CanDelete = true, Reason = "" };
    }

    /// <summary>
    /// 删除单个叶子业务节点；被守卫拦截时抛 <see cref="InvalidOperationException"/>（消息为中文原因）。
    /// 子节点已在 <see cref="CanDelete"/> 中拦截，因此这里只删自身；父节点删空后回写 IsHaveSun=false。
    /// </summary>
    public void Delete(int id)
    {
        var check = CanDelete(id);
        if (!check.CanDelete)
            throw new InvalidOperationException(check.Reason);

        using var db = new SageLightDbContext();
        var all = db.SysFileDictionaries.ToList();
        var target = all.FirstOrDefault(f => f.FileDictionaryId == id);
        if (target == null) return; // 守卫之后被并发删除，视为已完成

        var parentId = target.ParentId;
        db.SysFileDictionaries.Remove(target);

        if (parentId is int pid)
        {
            var parent = all.FirstOrDefault(f => f.FileDictionaryId == pid);
            if (parent != null && !all.Any(f => f.ParentId == pid && f.FileDictionaryId != id))
                parent.IsHaveSun = false;
        }

        db.SaveChanges();
    }

    private static ServiceTypeDeleteCheck Fail(string reason) =>
        new() { CanDelete = false, Reason = reason };

    // ============================ 映射与层级 ============================

    private static ServiceTypeNode Map(SysFileDictionary row, Dictionary<int, SysFileDictionary> map) => new()
    {
        Id = row.FileDictionaryId,
        FileType = row.FileType,
        Name = row.Name,
        ParentId = row.ParentId,
        Level = EffectiveLevel(row, map),
        Sort = row.Sort,
        Path = row.Path,
        CreateTime = row.CreateTime,
        CreateUserId = row.CreateUserId,
        IsLegacy = FileDictionaryRules.IsLegacyBusinessNode(row)
    };

    /// <summary>Level 有值且 &gt; 0 时直接用；历史空 Level 沿 ParentID 向上数深度（最多 10 层防环）。</summary>
    private static byte EffectiveLevel(SysFileDictionary node, Dictionary<int, SysFileDictionary> map)
    {
        if (node.Level is byte l && l > 0) return l;
        var depth = 1;
        var current = node;
        var guard = 0;
        while (current.ParentId is int pid && map.TryGetValue(pid, out current) && guard++ < MaxDepth)
            depth++;
        return (byte)depth;
    }

    // ============================ 名称与路径 ============================

    /// <summary>Trim 后校验：非空、≤ 50 字、不含路径分隔符或控制字符。</summary>
    private static string NormalizeName(string name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
            throw new ArgumentException("名称不能为空");
        if (trimmed.Length > FileDictionaryRules.NameMaxLength)
            throw new ArgumentException("名称过长（最多 50 字）");
        if (trimmed.Any(c => c == '\\' || c == '/' || char.IsControl(c)))
            throw new ArgumentException("名称不能包含路径分隔符或控制字符");
        return trimmed;
    }

    /// <summary>同父级、同为业务节点的重名判断（忽略大小写与首尾空格；用户目录不参与）。</summary>
    private static bool IsNameTaken(List<SysFileDictionary> all, int parentId, string name, int? excludeId = null) =>
        all.Any(f => FileDictionaryRules.IsBusinessNode(f)
                     && f.ParentId == parentId
                     && f.FileDictionaryId != (excludeId ?? 0)
                     && string.Equals((f.Name ?? string.Empty).Trim(), name,
                         StringComparison.OrdinalIgnoreCase));

    /// <summary>同级业务节点最大 Sort + 1（无 Sort 时从 1 开始）。</summary>
    private static short NextSort(List<SysFileDictionary> all, int parentId)
    {
        var max = all
            .Where(f => FileDictionaryRules.IsBusinessNode(f) && f.ParentId == parentId)
            .Max(f => f.Sort);
        return (short)((max ?? 0) + 1);
    }

    /// <summary>按「根 → 名称链」拼 Path：<c>服务体系\{一级名}\...\{自身名}\</c>（结尾带分隔符）。</summary>
    private static string BuildPathFromNames(SysFileDictionary node, List<SysFileDictionary> all)
    {
        var segments = new List<string>();
        var current = node;
        var guard = 0;
        while (current != null && guard++ <= MaxDepth + 1)
        {
            segments.Insert(0, (current.Name ?? string.Empty).Trim());
            if (current.ParentId is not int pid || pid <= 0)
                break;
            current = all.FirstOrDefault(f => f.FileDictionaryId == pid);
        }
        return RootName + "\\" + string.Join("\\", segments) + "\\";
    }

    /// <summary>某节点及其全部子孙节点（含自身）。改名同步 Path 时由 Task 2 使用。</summary>
    private static List<SysFileDictionary> CollectDescendants(int id, List<SysFileDictionary> all)
    {
        var result = new List<SysFileDictionary>();
        var target = all.FirstOrDefault(f => f.FileDictionaryId == id);
        if (target != null) Walk(target, all, result);
        return result;
    }

    private static void Walk(SysFileDictionary node, List<SysFileDictionary> all, List<SysFileDictionary> acc)
    {
        if (acc.Contains(node)) return;
        acc.Add(node);
        foreach (var child in all.Where(f => f.ParentId == node.FileDictionaryId))
            Walk(child, all, acc);
    }
}
