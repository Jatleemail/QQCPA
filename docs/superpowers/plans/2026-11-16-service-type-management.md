# 服务类型 / 子服务类型管理 Implementation Plan

> **Executed** — checkboxes are not maintained as completion state; see the SDD ledger.

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在系统管理下新增「服务类型管理」页面（模块 008013），对 `Sys_FileDictionary` 中 `FileType='ServiceSystem'` 的服务类型/子服务类型做增删改查，保护初始数据，并让变更立即出现在知识管理上传页的树里。

**Architecture:** 复用 `Sys_FileDictionary` 作为唯一数据源，新建独立的 `ServiceTypeService`（与知识库目录服务解耦）承载校验、初始数据判定、删除守卫和 `Path` 维护；页面采用左树 + 右侧内联表单；菜单通过幂等 SQL 注册；测试沿用后端直测 + STA 控件直测。

**Tech Stack:** .NET 9 WPF、DevExpress 26.1.4、EF Core 9、SQL Server、xUnit。

**Spec:** `docs/superpowers/specs/2026-11-15-service-type-management-design.md`

## Global Constraints

- DevExpress 包保持 `26.1.4`，不得升级或改为浮动版本。
- `QQCPA.FileServer.exe` 运行时不要构建 `QQCPA.sln`；统一构建/测试 `QQCPA.UITests/QQCPA.UITests.csproj`。
- 跑后端测试前不得有 `QQCPA.exe` 在运行。
- `database/*.sql` 必须保存为 **UTF-8 BOM**（无 BOM 会被 sqlcmd 按 GBK 解码，中文注释行会吞掉下一行）。
- 数据库连接：`Server=localhost;Database=sagelightdb;User Id=sa;Password=1qaz!QAZ`，sqlcmd 加 `-C`。
- 唯一数据源是 `Sys_FileDictionary`；不新建业务表、不复制数据。
- `FileType='ServiceSystem'`：Level 1 一级业务大类只读；Level 2 = 服务类型；Level 3+ 与 Level 为空的历史节点 = 子服务类型。
- 初始数据判定：`CreateTime is null or < 2026-11-16`（上线日边界）；初始节点不可删除，可改名/排序（改名需确认）。
- 新节点只建两级：服务类型父级必须是 Level 1，子服务类型父级必须是 Level 2。
- 删除顺序：初始数据 → 子节点 → 业务引用（项目/报告/编号规则/流程表单）→ 知识库文件。
- 模块号 `008013`，父模块 `008`，权限从 `008012` 复制。
- 测试数据统一 `UITEST_STYPE_` 前缀；`Dispose` 中自清理；不得修改初始节点数据。
- 权限只放页面层；服务层不判权限；页面提供 `CreateForTest/UpdateForTest/DeleteForTest` 直测缝。

## Review Focus

1. **改名一个带子孙的服务类型**：业务子孙 `Path` 要按当前名称重建（包括 `Path` 原本为空的节点），用户目录子孙只替换业务前缀并保留 `\/{id}` 后缀 → Task 2 `TC-STYPE-04`。
2. **尝试删除初始节点**：即使无引用、无子节点也必须拒绝并提示「初始」→ Task 3 `TC-STYPE-06`。
3. **删除被项目/报告/编号规则/流程表单引用的节点**：必须拒绝并给出引用数量，不能留下孤儿 → Task 3 `TC-STYPE-08`。
4. **名称包含 `\`、`/`、控制字符或与同级业务节点重名**：必须拒绝，避免污染 `Path` → Task 1 `TC-STYPE-03`。
5. **新增服务类型后回到知识管理上传页**：`KnowledgeUploadTab` 的树必须立刻包含新节点，无需重启 → Task 4 `TC-STYPE-10`。

---

### Task 1: 服务层骨架、初始判定、查询与新增

**Files:**
- Create: `QQCPA/Services/ServiceTypeService.cs`
- Modify: `QQCPA/Helpers/FileDictionaryRules.cs`
- Test: `QQCPA.UITests/ServiceTypeManagementTests.cs`

**Interfaces:**
- Consumes: `SageLightDbContext`、`SysFileDictionary`、`Session.CurrentUser`、`FileService.BuildFolderPath`。
- Produces:

```csharp
namespace QQCPA.Services;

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

public sealed class ServiceTypeService
{
    public List<ServiceTypeNode> GetAll();
    public ServiceTypeNode Get(int id);
    public int Create(int parentId, string name, short? sort = null);   // 返回新 ID
    public void Update(int id, string name, short? sort = null);        // Task 2
    public ServiceTypeReferenceCounts CountReferences(int id);           // Task 3
    public ServiceTypeDeleteCheck CanDelete(int id);                     // Task 3
    public void Delete(int id);                                          // Task 3
}
```

`QQCPA/Helpers/FileDictionaryRules.cs` 新增：

```csharp
public static readonly DateTime LegacyServiceCutoff = new(2026, 11, 16);
public static bool IsLegacyBusinessNode(SysFileDictionary node) =>
    node != null && IsBusinessNode(node) &&
    (node.CreateTime == null || node.CreateTime < LegacyServiceCutoff);
```

- [ ] **Step 1: 写失败测试（新增与校验）**

创建 `QQCPA.UITests/ServiceTypeManagementTests.cs`，使用 `[Collection("QQCPA Backend")]`、真实登录、`UITEST_STYPE_` 前缀、`Dispose` 清理。清理时按创建顺序的**反序**删除（先子后父），失败只写日志；测试若不慎留下父节点，`CleanupLeftovers()` 在构造函数里按 `Level` 降序清理。先写：

```csharp
[Fact(DisplayName = "TC-STYPE-01 在 Level 1 下新增服务类型")]
public void Create_ServiceType_UnderLevel1()
{
    var parent = FirstLevel1();
    var name = UniqueName("SVC");
    var id = _svc.Create(parent.Id, name, null);
    _created.Add(id);

    using var db = new SageLightDbContext();
    var row = db.SysFileDictionaries.Find(id)!;
    Assert.Equal(parent.Id, row.ParentId);
    Assert.Equal(2, row.Level);
    Assert.Equal("ServiceSystem", row.FileType);
    Assert.EndsWith(name + "\\", row.Path);
    Assert.StartsWith("服务体系\\", row.Path);
    Assert.True(db.SysFileDictionaries.Find(parent.Id)!.IsHaveSun);
    Assert.False(_svc.Get(id).IsLegacy);
}

[Fact(DisplayName = "TC-STYPE-02 在服务类型下新增子服务类型")]
public void Create_SubType_UnderServiceType()
{
    var parentId = CreateServiceType();
    var name = UniqueName("SUB");
    var id = _svc.Create(parentId, name, null);
    _created.Add(id);

    var node = _svc.Get(id);
    Assert.Equal(3, node.Level);
    Assert.Equal(parentId, node.ParentId);
    Assert.StartsWith(_svc.Get(parentId).Path, node.Path);
    Assert.EndsWith(name + "\\", node.Path);
}

[Fact(DisplayName = "TC-STYPE-03 非法新增全部拒绝")]
public void Create_Invalid_Throws()
{
    var serviceTypeId = CreateServiceType();
    var subId = _svc.Create(serviceTypeId, UniqueName("SUB"), null);
    _created.Add(subId);

    // 父级为 Level 3
    Assert.Throws<ArgumentException>(() => _svc.Create(subId, UniqueName("X"), null));
    // 父级是用户目录
    var folderId = FirstUserFolderId();
    Assert.Throws<ArgumentException>(() => _svc.Create(folderId, UniqueName("X"), null));
    // 空名 / 超长 / 分隔符
    Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, "   ", null));
    Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, new string('长', 51), null));
    Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, "A\\B", null));
    Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, "A/B", null));
    // 同级重名
    var existing = _svc.Get(subId)!.Name;
    Assert.Throws<ArgumentException>(() => _svc.Create(serviceTypeId, existing, null));
}
```

辅助方法（同文件）：

```csharp
private ServiceTypeNode FirstLevel1() =>
    _svc.GetAll().First(n => n.Level == 1);
private int CreateServiceType() =>
    Track(_svc.Create(FirstLevel1().Id, UniqueName("SVC"), null));
private int FirstUserFolderId() { using var db = new SageLightDbContext();
    return db.SysFileDictionaries.First(f => f.FileType == "Folder").FileDictionaryId; }
private int Track(int id) { _created.Add(id); return id; }
private static string UniqueName(string kind) =>
    $"UITEST_STYPE_{kind}_{Guid.NewGuid().ToString("N")[..6]}";
```

- [ ] **Step 2: 运行测试确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ServiceTypeManagementTests" 2>&1 | tail -20`
Expected: 编译失败（`ServiceTypeService` / `IsLegacyBusinessNode` 不存在）。

- [ ] **Step 3: 实现 `IsLegacyBusinessNode` 与 `ServiceTypeService` 的查询/新增**

关键实现约定：

- **上下文生命周期**：`ServiceTypeService` 的每个公共方法内部新建 `using var db = new SageLightDbContext();`，
  不要用一个长生命周期的字段上下文。否则测试里另一个上下文改了 `Path` 后，服务仍可能拿到跟踪缓存里的旧实体。
- `GetAll()`：读全部 `SysFileDictionary`，只保留 `FileType='ServiceSystem'`；按 `Level`（推算后）、`Sort`、`Name` 排序；映射为 `ServiceTypeNode`，`IsLegacy = FileDictionaryRules.IsLegacyBusinessNode(row)`。
- `Get(id)`：不存在时返回 `null`（项目 `<Nullable>disable</Nullable>`）。
- 推算层级（Level 为空）：从节点沿 `ParentId` 向上走，深度即有效层级，最多 10 层防环：

```csharp
private static byte EffectiveLevel(SysFileDictionary node, Dictionary<int, SysFileDictionary> map)
{
    if (node.Level is byte l && l > 0) return l;
    var depth = 1;
    var current = node;
    var guard = 0;
    while (current.ParentId is int pid && map.TryGetValue(pid, out current) && guard++ < 10)
        depth++;
    return (byte)depth;
}
```

- 名称规范化：`Trim()`；空 → `ArgumentException("名称不能为空")`；长度 > 50 → `ArgumentException("名称过长（最多 50 字）")`；包含 `\`、`/` 或 `char.IsControl` → `ArgumentException("名称不能包含路径分隔符或控制字符")`。
- 同级重名：只比较同 `ParentID` 且 `FileType='ServiceSystem'` 的节点，`StringComparison.OrdinalIgnoreCase`，排除自身。
- `Create` 父级规则：父节点必须存在且 `FileType='ServiceSystem'`；父有效层级为 1 → 新节点 Level 2；为 2 → 新节点 Level 3；其他 → `ArgumentException("新增只能挂在业务大类或服务类型下")`。
- 新节点字段：`FileType="ServiceSystem"`、`ParentId=parentId`、`Level=parentLevel+1`、`Sort = sort ?? 同级最大 Sort + 1`、`IsHaveSun=false`、`Path=BuildPathFromNames(...)`、`CreateTime=DateTime.Now`、`CreateUserId=Session.CurrentUser?.UserId`。
- 父节点存在行 `IsHaveSun = true`。
- `BuildPathFromNames`：从根到该节点的名称链拼 `服务体系\{Level1名}\...\{自身名}\`（反斜杠、结尾带分隔符）；父链中任一 `Path` 为空也不影响，因为按名称重算。
- 私有辅助方法签名（后续任务复用）：
  `private static string BuildPathFromNames(SysFileDictionary node, List<SysFileDictionary> all)`；
  `private static List<SysFileDictionary> CollectDescendants(int id, List<SysFileDictionary> all)`（Task 2 使用）；
  `private static string NormalizeName(string name)`；`private static bool IsNameTaken(...)`。

- [ ] **Step 4: 运行测试确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ServiceTypeManagementTests" 2>&1 | tail -20`
Expected: TC-STYPE-01/02/03 全部通过。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Helpers/FileDictionaryRules.cs QQCPA/Services/ServiceTypeService.cs QQCPA.UITests/ServiceTypeManagementTests.cs
git commit -m "feat(system): 服务类型服务层支持查询与新增"
```

---

### Task 2: 改名/排序与子树 Path 重建

**Files:**
- Modify: `QQCPA/Services/ServiceTypeService.cs`
- Modify: `QQCPA.UITests/ServiceTypeManagementTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `ServiceTypeNode`、`ServiceTypeService.Get/Create`、`BuildPathFromNames`。
- Produces: `void ServiceTypeService.Update(int id, string name, short? sort = null)`。

- [ ] **Step 1: 写失败测试**

追加到 `ServiceTypeManagementTests.cs`：

```csharp
[Fact(DisplayName = "TC-STYPE-04 改名/排序并重建子树 Path")]
public void Update_Rename_RebuildsPaths()
{
    var parentId = CreateServiceType();
    var subId = Track(_svc.Create(parentId, UniqueName("SUB"), null));
    var newName = UniqueName("REN");

    _svc.Update(parentId, newName, 77);

    var parent = _svc.Get(parentId)!;
    Assert.Equal(newName, parent.Name);
    Assert.Equal((short)77, parent.Sort);
    Assert.EndsWith(newName + "\\", parent.Path);
    Assert.StartsWith(parent.Path, _svc.Get(subId)!.Path);

    // 子孙 Path 原本为空时也要按名称重建
    using (var db = new SageLightDbContext())
    {
        db.SysFileDictionaries.Find(subId)!.Path = null;
        db.SaveChanges();
    }
    _svc.Update(parentId, newName + "2", null);
    Assert.StartsWith(_svc.Get(parentId)!.Path, _svc.Get(subId)!.Path);

    // Level 1 只读
    Assert.Throws<InvalidOperationException>(() =>
        _svc.Update(FirstLevel1().Id, UniqueName("BAD"), null));
    // 同级重名 / 分隔符拒绝
    var sibling = Track(_svc.Create(parentId, UniqueName("SIB"), null));
    var siblingName = _svc.Get(sibling)!.Name;
    Assert.Throws<ArgumentException>(() => _svc.Update(subId, siblingName, null));
    Assert.Throws<ArgumentException>(() => _svc.Update(subId, "A/B", null));
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-STYPE-04|FullyQualifiedName~Update_Rename" 2>&1 | tail -20`
Expected: FAIL（`Update` 未实现或未拒绝 Level 1）。

- [ ] **Step 3: 实现 `Update`**

规则：

- 节点必须存在且 `FileType='ServiceSystem'`，否则 `InvalidOperationException("节点不存在或不是业务字典节点")`。
- 有效层级为 1 → `InvalidOperationException("一级业务大类只读")`。
- 名称校验与同级重名（排除自身）复用 Task 1 的规则。
- 改名后的 `Path` 重建（库里有 `Path` 为空和前缀不一致的历史数据，不能假设旧前缀匹配）：

```csharp
var all = _db.SysFileDictionaries.ToList();
var target = all.First(...);                 // 校验后
var oldName = target.Name;
target.Name = trimmed;
target.Sort = sort;
if (!string.Equals(oldName, trimmed, StringComparison.Ordinal))
{
    var oldPath = target.Path;
    var newPath = BuildPathFromNames(target, all);   // 名称已更新
    target.Path = newPath;
    foreach (var d in CollectDescendants(target.FileDictionaryId, all))
    {
        if (d.FileType == FileDictionaryRules.BusinessFileType)
            d.Path = BuildPathFromNames(d, all);
        else if (!string.IsNullOrEmpty(oldPath) && !string.IsNullOrEmpty(d.Path) &&
                 d.Path.StartsWith(oldPath, StringComparison.OrdinalIgnoreCase))
            d.Path = newPath + d.Path.Substring(oldPath.Length);
    }
}
_db.SaveChanges();
```

- `BuildPathFromNames` 必须使用**当前**（已改名的）节点名重建完整父链；`CollectDescendants` 递归收集所有子孙（含 `Folder`）。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ServiceTypeManagementTests" 2>&1 | tail -20`
Expected: 全部通过。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ServiceTypeService.cs QQCPA.UITests/ServiceTypeManagementTests.cs
git commit -m "feat(system): 服务类型支持改名排序并同步子树路径"
```

---

### Task 3: 删除守卫与引用统计

**Files:**
- Modify: `QQCPA/Services/ServiceTypeService.cs`
- Modify: `QQCPA.UITests/ServiceTypeManagementTests.cs`

**Interfaces:**
- Consumes: Task 1 的 `ServiceTypeNode`、`IsLegacyBusinessNode`；`FileService.BuildFolderPath`。
- Produces:
  - `ServiceTypeReferenceCounts CountReferences(int id)`
  - `ServiceTypeDeleteCheck CanDelete(int id)`
  - `void Delete(int id)`

- [ ] **Step 1: 写失败测试**

```csharp
[Fact(DisplayName = "TC-STYPE-05 删除新增的无引用叶子")]
public void Delete_NewLeaf_Succeeds()
{
    var parentId = CreateServiceType();
    var childId = Track(_svc.Create(parentId, UniqueName("SUB"), null));
    Assert.True(_svc.CanDelete(childId).CanDelete);
    _svc.Delete(childId);
    _created.Remove(childId);
    Assert.Null(SafeGet(childId));
    Assert.False(_svc.Get(parentId)!.IsLegacy);
    using var db = new SageLightDbContext();
    Assert.False(db.SysFileDictionaries.Find(parentId)!.IsHaveSun == true);
}

[Fact(DisplayName = "TC-STYPE-06 删除初始节点被拒绝")]
public void Delete_Legacy_Rejected()
{
    var legacy = _svc.GetAll().First(n => n.IsLegacy);
    var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(legacy.Id));
    Assert.Contains("初始", ex.Message);
    Assert.False(_svc.CanDelete(legacy.Id).CanDelete);
}

[Fact(DisplayName = "TC-STYPE-07 有子节点时拒绝删除")]
public void Delete_WithChildren_Rejected()
{
    var parentId = CreateServiceType();
    var childId = Track(_svc.Create(parentId, UniqueName("SUB"), null));
    var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(parentId));
    Assert.Contains("子节点", ex.Message);
    _svc.Delete(childId);
    _created.Remove(childId);
    _svc.Delete(parentId);
    _created.Remove(parentId);
}

[Fact(DisplayName = "TC-STYPE-08 被编号规则引用时拒绝删除")]
public void Delete_Referenced_Rejected()
{
    var id = CreateServiceType();
    using (var db = new SageLightDbContext())
    {
        var template = db.ProjNumberRules.AsNoTracking().First();
        db.ProjNumberRules.Add(new ProjNumberRule
        {
            ReferenceId = template.ReferenceId,
            InstitutionId = template.InstitutionId,
            Annual = "2099",
            ServiceTypeId = id,
            MarkName = "UTST" + Guid.NewGuid().ToString("N")[..3],
            DigitCapacity = 4,
            InitialNumber = 1,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId ?? 0
        });
        db.SaveChanges();
    }
    try
    {
        var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(id));
        Assert.Contains("编号规则", ex.Message);
        Assert.Equal(1, _svc.CountReferences(id).NumberRules);
    }
    finally
    {
        using var db = new SageLightDbContext();
        foreach (var r in db.ProjNumberRules.Where(r => r.ServiceTypeId == id).ToList())
            db.ProjNumberRules.Remove(r);
        db.SaveChanges();
    }
}

[Fact(DisplayName = "TC-STYPE-09 节点下有知识库文件时拒绝删除")]
public void Delete_WithKnowledgeFile_Rejected()
{
    var id = CreateServiceType();
    var dir = new FileService().BuildFolderPath(id);
    using (var db = new SageLightDbContext())
    {
        db.FileManagements.Add(new FileManagement
        {
            Name = "UITEST_STYPE_file.txt",
            Profession = 0,
            ServiceType = 0,
            Path = dir,
            FullPath = dir + "/UITEST_STYPE_file.txt",
            FileSize = 1,
            FileType = "txt",
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId ?? 0
        });
        db.SaveChanges();
    }
    try
    {
        var ex = Assert.Throws<InvalidOperationException>(() => _svc.Delete(id));
        Assert.Contains("知识库文件", ex.Message);
    }
    finally
    {
        using var db = new SageLightDbContext();
        foreach (var f in db.FileManagements.Where(f => f.Name == "UITEST_STYPE_file.txt").ToList())
            db.FileManagements.Remove(f);
        db.SaveChanges();
    }
}
```

`SafeGet(int id)` 用 `_svc.GetAll().FirstOrDefault(n => n.Id == id)`（`Get` 在节点不存在时应返回 `null`；若实现选择抛异常，则测试改用 `GetAll` 查询）。

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-STYPE-05|FullyQualifiedName~TC-STYPE-06|FullyQualifiedName~TC-STYPE-07|FullyQualifiedName~TC-STYPE-08|FullyQualifiedName~TC-STYPE-09" 2>&1 | tail -25`
Expected: FAIL（`CanDelete/Delete/CountReferences` 未实现）。

- [ ] **Step 3: 实现 `CountReferences / CanDelete / Delete`**

`CountReferences(id)`：

```csharp
var projects = _db.ProjBaseInfos.Count(p => p.ServiceTypeId == id || p.SubServiceTypeId == id);
var reports = _db.ProjReportInfos.Count(r => r.SunServiceTypeId == id);
var rules = _db.ProjNumberRules.Count(r => r.ServiceTypeId == id);
var flows = _db.FlowFormTypes.Count(f => f.ServiceTypeId == id);
var dir = new FileService().BuildFolderPath(id).Replace('\\', '/').TrimEnd('/');
var back = dir.Replace('/', '\\');
var files = _db.FileManagements.Count(f =>
    f.Path == dir || f.Path.StartsWith(dir + "/") ||
    f.Path == back || f.Path.StartsWith(back + "\\"));
```

`CanDelete(id)` 按顺序返回第一个不通过的原因：

1. 节点不存在或非 `ServiceSystem` → `"节点不存在或不是业务字典节点"`；
2. `IsLegacyBusinessNode` → `"「{Name}」是初始数据，不能删除"`；
3. 任意子节点（含 `Folder`）→ `"「{Name}」下还有 {n} 个子节点，请先删除子节点"`；
4. `CountReferences` 任一 > 0 →
   `"「{Name}」已被引用（项目 {p}、报告 {r}、编号规则 {n}、流程表单 {f}），不能删除"`；
5. 知识库文件 > 0 → `"「{Name}」下还有 {k} 个知识库文件，不能删除"`；
6. 通过 → `CanDelete = true, Reason = ""`。

`Delete(id)`：先调 `CanDelete(id)`，不通过则 `throw new InvalidOperationException(check.Reason)`；
通过后删除该行（有子节点已被拦截，所以只删自己），若父节点已无任何子节点则把 `IsHaveSun=false`，`SaveChanges()`。

- [ ] **Step 4: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ServiceTypeManagementTests" 2>&1 | tail -25`
Expected: 全部通过；测试结束后库中无 `UITEST_STYPE_` 残留。

- [ ] **Step 5: 提交**

```bash
git add QQCPA/Services/ServiceTypeService.cs QQCPA.UITests/ServiceTypeManagementTests.cs
git commit -m "feat(system): 服务类型删除守卫与引用统计"
```

---

### Task 4: 即时反映到 KnowledgeUploadTab

**Files:**
- Modify: `QQCPA.UITests/ServiceTypeManagementTests.cs`

**Interfaces:**
- Consumes: Task 1 `ServiceTypeService.Create`；`KnowledgeUploadTab`（`Views/KnowledgeManagement`）。
- Produces: 无生产代码（验证已有「切页重建 + 构造时读库」的行为）。

- [ ] **Step 1: 写测试**

```csharp
[Fact(DisplayName = "TC-STYPE-10 新增后 KnowledgeUploadTab 树立即可见")]
public void Create_ReflectsInKnowledgeUploadTab()
{
    var id = Track(_svc.Create(FirstLevel1().Id, UniqueName("VIS"), null));
    var name = _svc.Get(id)!.Name;

    var found = RunOnSta(() =>
    {
        BackendSession.LoginAsTestUser();
        var tab = new KnowledgeUploadTab();
        var tree = (TreeView)tab.FindName("treeView")!;
        return ContainsName(tree.Items, name);
    });

    Assert.True(found, $"知识上传页的树中应包含新节点「{name}」");
}
```

`ContainsName` 递归遍历 `TreeViewItem.Header`：若 Header 是 `StackPanel`，取其中 `TextBlock.Text`。

同时在测试类里补一个私有 STA 辅助方法（Task 6 复用，只定义一次）：

```csharp
private static T RunOnSta<T>(Func<T> action)
{
    T result = default!;
    Exception? error = null;
    var thread = new Thread(() => { try { result = action(); } catch (Exception ex) { error = ex; } });
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    thread.Join(TimeSpan.FromSeconds(180));
    if (error != null) throw new InvalidOperationException("STA 线程执行失败：" + error.Message, error);
    return result;
}
```

- [ ] **Step 2: 运行确认**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-STYPE-10" 2>&1 | tail -20`
Expected: PASS。若失败，先确认 `KnowledgeUploadTab` 构造函数确实调用 `LoadTree()`（`KnowledgeUploadTab.xaml.cs:30-34`），不要加缓存。

- [ ] **Step 3: 提交**

```bash
git add QQCPA.UITests/ServiceTypeManagementTests.cs
git commit -m "test(system): 验证新增服务类型即时反映到知识上传树"
```

---

### Task 5: 菜单注册、入口映射与模块常量

**Files:**
- Create: `database/service-type-management-menu.sql`
- Modify: `QQCPA.UITests/BackendSession.cs`
- Modify: `QQCPA.UITests/ServiceTypeManagementTests.cs`

**Interfaces:**
- Consumes: `Sys_Module` / `Sys_RoleModule` 表结构；`008012` 的权限行。
- Produces: 模块 `008013`；`BackendSession.ServiceTypeModuleId`。

- [ ] **Step 1: 写失败测试（菜单与权限）**

```csharp
[Fact(DisplayName = "TC-STYPE-11 模块 008013 与角色授权")]
public void Module_008013_Registered()
{
    using var db = new SageLightDbContext();
    var module = db.SysModules.AsNoTracking().FirstOrDefault(m => m.ModuleId == "008013");
    Assert.NotNull(module);
    Assert.Equal("008", module!.ParentModuleId);
    Assert.Equal("SystemManagement/ServiceTypePage.xaml", module.NavigateUri);
    Assert.True(module.IsListMenu == true);

    var roles = db.SysRoleModules.AsNoTracking()
        .Where(r => r.ModuleId == "008013").Select(r => r.RoleId).ToList();
    Assert.Contains((short)3, roles);
    Assert.Contains((short)4, roles);
}
```

（`SysRoleModules` 的实际 DbSet 名以 `SageLightDbContext` 为准；类型按现有模型调整。）

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-STYPE-11" 2>&1 | tail -20`
Expected: FAIL（模块不存在）。

- [ ] **Step 3: 写 SQL 并执行**

`database/service-type-management-menu.sql`（**必须 UTF-8 BOM**）：

```sql
SET NOCOUNT ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM dbo.Sys_Module WHERE ModuleID = '008013')
    INSERT INTO dbo.Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('008013', N'服务类型管理', '008', 'SystemManagement/ServiceTypePage.xaml',
         1, 0, 1012, NULL, NULL, 0, GETDATE(), 211);

INSERT INTO dbo.Sys_RoleModule
    (RoleID, ModuleID, CanLook, CanCreate, CanModify, CanDelete, CanManage, CreateTime, CreateUserID)
SELECT rm.RoleID, '008013', rm.CanLook, rm.CanCreate, rm.CanModify, rm.CanDelete, rm.CanManage,
       GETDATE(), 211
FROM dbo.Sys_RoleModule rm
WHERE rm.ModuleID = '008012'
  AND NOT EXISTS (SELECT 1 FROM dbo.Sys_RoleModule x
                  WHERE x.RoleID = rm.RoleID AND x.ModuleID = '008013');

COMMIT TRANSACTION;
```

写完后验证 BOM 并执行：

```bash
head -c 3 database/service-type-management-menu.sql | od -An -tx1   # 期望 ef bb bf
sqlcmd -S localhost -d sagelightdb -U sa -P '1qaz!QAZ' -C -i database/service-type-management-menu.sql
```

- [ ] **Step 4: 注册模块常量**

`QQCPA.UITests/BackendSession.cs` 增加：

```csharp
public const string ServiceTypeModuleId = "008013"; // 服务类型管理 Sys_FileDictionary
```

- [ ] **Step 5: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-STYPE-11" 2>&1 | tail -20`
Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add database/service-type-management-menu.sql QQCPA.UITests/BackendSession.cs QQCPA.UITests/ServiceTypeManagementTests.cs
git commit -m "feat(system): 注册服务类型管理菜单与模块权限"
```

---

### Task 6: 页面 UI、权限闸门与直测缝

**Files:**
- Create: `QQCPA/Views/SystemManagement/ServiceTypePage.xaml`
- Create: `QQCPA/Views/SystemManagement/ServiceTypePage.xaml.cs`
- Modify: `QQCPA/MainWindow.xaml.cs`（`ResolvePage` + `ModuleDevExpressIcons`）
- Modify: `QQCPA.UITests/ServiceTypeManagementTests.cs`

**Interfaces:**
- Consumes: Task 1~3 的 `ServiceTypeService` 全部 API；`Session.CanCreate/CanModify/CanDelete`；`BackendSession.ServiceTypeModuleId`。
- Produces:

```csharp
public partial class ServiceTypePage : UserControl
{
    public const string ModuleId = "008013";
    public int CreateForTest(int parentId, string name, short? sort = null);
    public void UpdateForTest(int id, string name, short? sort = null);
    public void DeleteForTest(int id);
    public void ReloadForTest();   // 未挂到窗口时 Page_Loaded 不会触发，测试用它显式加载树
}
```

三个 `*ForTest` 方法先做权限判断，无权限时 `throw new UnauthorizedAccessException("无…权限")`；UI 事件处理器只调用它们。

- [ ] **Step 1: 写失败测试（页面构造 + 权限）**

注意：仓库里的 `RunOnSta` 会把异常包成 `InvalidOperationException` 重新抛出，
所以**不能在 `RunOnSta` 的 lambda 里用 `Assert.Throws`**；在 lambda 里用下面的 `Throws<T>` 辅助方法返回布尔值。

```csharp
private static bool Throws<T>(Action action) where T : Exception
{
    try { action(); return false; }
    catch (T) { return true; }
}

[Fact(DisplayName = "TC-STYPE-12 无权限时不执行新增/删除")]
public void Page_WithoutPermission_Rejects()
{
    var parentId = FirstLevel1().Id;
    var (createDenied, deleteDenied, allowedId) = RunOnSta(() =>
    {
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ServiceTypeModuleId;
        var page = new ServiceTypePage();
        var snapshot = BackendSession.EnterRestrictedScope();
        bool c, d;
        try
        {
            c = Throws<UnauthorizedAccessException>(() =>
                page.CreateForTest(parentId, UniqueName("DENY"), null));
            d = Throws<UnauthorizedAccessException>(() =>
                page.DeleteForTest(parentId));
        }
        finally { BackendSession.RestoreScope(snapshot); }

        var ok = page.CreateForTest(parentId, UniqueName("ALLOW"), null);
        return (c, d, ok);
    });

    Assert.True(createDenied);
    Assert.True(deleteDenied);
    _created.Add(allowedId);
    Assert.NotNull(_svc.Get(allowedId));
}

[Fact(DisplayName = "TC-STYPE-13 页面可构造并加载树")]
public void Page_Constructs_And_LoadsTree()
{
    var (hasTree, rootCount) = RunOnSta(() =>
    {
        BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ServiceTypeModuleId;
        var page = new ServiceTypePage();
        page.ReloadForTest();
        var tree = (TreeView)page.FindName("treeView")!;
        return (tree != null, tree.Items.Count);
    });
    Assert.True(hasTree);
    Assert.Equal(1, rootCount);   // 只有虚拟根「服务体系」
}
```

- [ ] **Step 2: 运行确认失败**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-STYPE-12|FullyQualifiedName~TC-STYPE-13" 2>&1 | tail -20`
Expected: 编译失败（`ServiceTypePage` 不存在）。

- [ ] **Step 3: 创建页面 XAML**

布局（XAML 具体样式可参考 `InstitutionPage.xaml`，控件名必须一致）：

- 根 `Grid` 两行：工具栏 `Auto`、内容 `*`。
- 工具栏：`Button x:Name="BtnAddServiceType"`（Content「新增服务类型」）、`BtnAddSubType`（「新增子服务类型」）、
  `BtnDelete`（「删除」）、`BtnRefresh`（「刷新」）、`dxe:TextEdit x:Name="TxtSearch"`、`TextBlock x:Name="TxtStatus"`。
- 内容三列：`TreeView x:Name="treeView"`（宽 340）、`GridSplitter`、右侧表单 `Border`。
- 右侧表单字段（全部只读或可编辑按模式切换）：
  `dxe:TextEdit TxtName`、`TextBlock TxtParent`、`TextBlock TxtType`、`dxe:SpinEdit TxtSort`、
  `TextBlock TxtCreated`、`TextBlock TxtOrigin`、`Button BtnSave`（「保存」）、`Button BtnCancelEdit`（「取消」）。
- `UserControl Loaded="Page_Loaded"`；树 `SelectedItemChanged="Tree_SelectedItemChanged"`；
  搜索 `EditValueChanged="Search_EditValueChanged"`。

- [ ] **Step 4: 实现页面行为**

必须满足：

- `Page_Loaded` → `ReloadTree()`。
- `ReloadTree(int? selectId = null)`：`_all = _service.GetAll()`；按 `ParentId` 建子节点查找；
  虚拟根「服务体系」（Tag=0）；只显示 `FileType='ServiceSystem'`；搜索时保留匹配节点及其祖先。
- 树节点 Header：`StackPanel` 内放名称 `TextBlock`；`IsLegacy` 时再放一个灰色 `TextBlock Text="初始"`。
- `Tree_SelectedItemChanged` → `ShowNode(node)`：填充名称/排序、上级路径（按名称链拼）、类型
  （Level 1 → 业务大类，Level 2 → 服务类型，其余 → 子服务类型）、创建信息、来源（初始/新增）；`IsLegacy` 时删除按钮禁用。
- `BtnAddServiceType_Click`：定位当前选中节点的有效 Level 1 祖先；找不到提示「请先选择一个业务大类」；
  进入新增模式，父级/类型只读。
- `BtnAddSubType_Click`：定位有效 Level 2 祖先；找不到提示「请先选择一个服务类型」；进入新增模式。
- `BtnSave_Click`：名称 `Trim()`；新增调 `CreateForTest`，编辑调 `UpdateForTest`；
  初始节点改名且名称变化时先弹 `MessageBox` 确认；成功后在 `TxtStatus` 显示「已保存」并 `ReloadTree(id)`。
- `BtnDelete_Click`：调 `_service.CanDelete`，不通过弹原因；通过后 `MessageBox` 确认，再 `DeleteForTest`；
  成功刷新并清空表单。
- `BtnRefresh_Click` → `ReloadTree(_selectedId)`；`Search_EditValueChanged` → `ReloadTree(_selectedId)`。
- `*ForTest` 权限闸门使用 `Session.CanCreate/CanModify/CanDelete(ModuleId)`。
- `public void ReloadForTest() => ReloadTree();`，供未挂窗口的 STA 测试显式加载。
- `QQCPA/MainWindow.xaml.cs`：`ModuleDevExpressIcons` 增加
  `["008013"] = "svgimages/icon builder/actions_list.svg", // 服务类型管理`；
  `ResolvePage` 增加 `"SystemManagement/ServiceTypePage" => new QQCPA.Views.SystemManagement.ServiceTypePage(),`。
  这两处必须和页面类在同一个任务里提交，否则 Task 5 会因 `ServiceTypePage` 不存在而编译失败。
- 捕获 `ArgumentException` / `InvalidOperationException` / `UnauthorizedAccessException`，用 `MessageBox` 显示消息，
  不吞异常类型信息。

- [ ] **Step 5: 运行确认通过**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~TC-STYPE-12|FullyQualifiedName~TC-STYPE-13" 2>&1 | tail -20`
Expected: PASS。

- [ ] **Step 6: 提交**

```bash
git add QQCPA/Views/SystemManagement/ServiceTypePage.xaml QQCPA/Views/SystemManagement/ServiceTypePage.xaml.cs QQCPA/MainWindow.xaml.cs QQCPA.UITests/ServiceTypeManagementTests.cs
git commit -m "feat(system): 服务类型管理页面、入口与权限闸门"
```

---

### Task 7: 构建、全量验证与收尾

**Files:**
- Modify: 本计划与设计文档（如需记录实施偏差）
- Test: `QQCPA.UITests/ServiceTypeManagementTests.cs`

**Interfaces:**
- Consumes: 前 6 个任务的全部产物。
- Produces: 可运行的完整功能与通过的测试套件。

- [ ] **Step 1: 确认环境**

```bash
tasklist //FI "IMAGENAME eq QQCPA.exe" | tail -2       # 必须无 QQCPA.exe
tasklist //FI "IMAGENAME eq QQCPA.FileServer.exe" | tail -2  # 应在跑（测试需要 FTP/健康检查）
```

全新 worktree 必须先构建 `QQCPA.FileServer/QQCPA.FileServer.csproj`，否则全量套件里
`TC-CHATAPI-06/07` 会因缺少 FileServer 可执行文件/依赖而失败。

- [ ] **Step 2: 构建测试工程（不要构建 sln）**

Run: `dotnet build QQCPA.UITests/QQCPA.UITests.csproj 2>&1 | tail -8`
Expected: `0 个错误`。

- [ ] **Step 3: 跑本功能聚焦套件**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ServiceTypeManagementTests" 2>&1 | tail -25`
Expected: 13 个用例全部通过，0 失败。

- [ ] **Step 4: 跑受影响的回归过滤器**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~SystemMgmtCrudTests|FullyQualifiedName~KnowledgeUploadTabInteractionTests|FullyQualifiedName~ProjectWindow" 2>&1 | tail -25`
Expected: 全部通过；确认没有破坏系统管理 CRUD、知识上传树和项目窗口。

- [ ] **Step 5: 跑全量套件**

Run: `dotnet test QQCPA.UITests/QQCPA.UITests.csproj --no-build 2>&1 | tail -30`
Expected: 失败 0；跳过 6（聊天 UI 本机无合成输入）；总数 = 原 800 + 本次新增用例数。

- [ ] **Step 6: 更新文档并提交**

若实现与设计有偏差，更新设计文档的「Builder check 决议」或本计划；然后：

```bash
git add docs/superpowers/specs/2026-11-15-service-type-management-design.md docs/superpowers/plans/2026-11-16-service-type-management.md
git commit -m "docs(system): 服务类型管理设计与计划收尾"
```

---

## Self-Review

- **Spec coverage:** 目标 1（页面/模块）→ Task 5/6；目标 2（增删改查）→ Task 1/2/3/6；目标 3（初始保护）→ Task 1/3；目标 4（删除守卫）→ Task 3；目标 5（即时反映）→ Task 4；目标 6（权限）→ Task 5/6。非目标均未展开。
- **Step scan:** 每个测试步骤含名称与断言；实现步骤只给签名、关键规则和必要算法；验证步骤含命令与预期。
- **Type consistency:** `ServiceTypeNode`/`ServiceTypeReferenceCounts`/`ServiceTypeDeleteCheck`、`Create/Update/CanDelete/Delete/CountReferences`、`CreateForTest/UpdateForTest/DeleteForTest` 在各任务中名称一致。
- **Review Focus:** 五项均在对应任务的测试中有覆盖（Task 2/3/1/4）。
- **Proportion:** 计划约 500 行，设计约 300 行；代码块以测试断言和必要算法为主，未逐行转录实现。
