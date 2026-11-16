# 服务类型 / 子服务类型管理（系统管理）设计

- 日期：2026-11-15
- 状态：已确认（2026-11-16）
- 相关模块：系统管理（008）→ 新页面 008013 服务类型管理

## 1. 背景

项目窗口（`ProjectWindow`）的「服务类型」「子服务类型」下拉、项目列表、财务数据汇总、项目报告等页面，读的都是
`Sys_FileDictionary` 中 `FileType='ServiceSystem'` 的节点：

- `Level = 1`：一级业务大类（鉴证业务 / 服务业务 / 咨询业务 / 其他业务），固定 4 个；
- `Level = 2`：服务类型，12 个；
- `Level >= 3`：子服务类型，102 个；另有 21 个 `Level` 为空、`ParentID` 正常指向服务类型的旧数据，
  以及 3 个 `Level = 4` 的节点，语义上都算子服务类型；
- `ParentID` 维系父子结构，`Sort` 排序，`Path` 存显示路径，`IsHaveSun` 标记是否有子节点。

知识管理 → 文件搜索 → 上传 Tab 的 `treeView` 也读同一张表（`FileDictionaryService.GetAll()`），
因此它天然就是这套业务字典的可视化，只是没有维护入口。现状：

- 新增服务类型/子服务类型只能直接改库；
- 知识页对 `FileType='ServiceSystem'` 的节点禁止删除（2026-10-09 的需求：「初始值不能删除」），
  知识页也不允许改名。

本次需求：

1. 在系统管理下新增一个页面，对服务类型、子服务类型做增删改查；
2. 保留父子结构，页面要便于维护这种层级数据；
3. 新增后立刻反映到知识管理上传页的 `treeView`（以及读同一张表的项目窗口下拉）。

## 2. 目标 / 非目标 / 反目标

### 目标

1. 系统管理下新增「服务类型管理」页面（模块 `008013`），采用「左树 + 右侧内联表单」。
2. 支持新增服务类型（父级为一级业务大类）、新增子服务类型（父级为服务类型）、改名、改排序、删除。
3. 初始数据（本功能上线前已存在的节点）不可删除；改名/排序允许，但改名需二次确认。
4. 删除前检查子节点、业务引用、知识库文件，任一存在即拒绝并说明原因。
5. 数据变更后回到知识管理上传页立即可见；项目窗口等下拉同样读到最新数据。
6. 页面权限沿用模块权限（`008013`）的 `CanCreate / CanModify / CanDelete`。

### 非目标

- 不新建业务表，不复制数据，不改 `ProjectWindow` / 知识树的读取逻辑。
- 不做拖拽排序、批量导入导出、软删除、节点移动（改父级）、一级业务大类管理。
- 不清理物理 FTP 目录，不删除知识库文件。
- 不改变知识页现有的删除规则（业务节点仍然不能从知识页删）。

### 反目标（即使功能“能用”也算失败）

- 出现第二份服务类型数据源，或项目窗口读不到新数据。
- 删除初始节点或被引用节点，导致历史项目/报告出现孤儿引用。
- 破坏 `Sys_FileDictionary.Path` 约定，影响之后在业务节点下新建用户目录。

## 3. 现状与约束

- 表：`Sys_FileDictionary`，主键 `FileDictionaryID`（自增），`Name` 为 `nvarchar(50)`（50 字上限）。
- `FileType`：`ServiceSystem` = 业务字典；`Folder` = 知识库里用户建的目录。
- 数据分布（2026-11-15 实测）：`ServiceSystem` 共 142 行，其中 Level 1 = 4、Level 2 = 12、
  Level 3 = 102、Level 4 = 3、Level 为空 = 21。
- `CreateTime` 分布：2005 年 1 行、2006 年 103 行、2007~2014 年 26 行、为空 12 行（合计 142 行）；
  `CreateUserID` 均为 30。**不是所有初始数据都创建于 2006 年**。
- 业务引用量（删除风险）：`Proj_BaseInfo.ServiceTypeID` 20,590 行、`Proj_ReportInfo.SunServiceTypeID`
  24,093 行、`Proj_NumberRule.ServiceTypeID` 647 行、`Flow_FormType.ServiceTypeID` 13 行；
  `Proj_BaseInfo.SubServiceTypeID` 当前 0 行。`File_Management.ServiceType` 当前全为 0。
- 数据库**没有**指向 `Sys_FileDictionary` 的外键，删除不会报错，只会留下孤儿引用——应用层必须先拦。
- `Path` 约定：业务节点的历史格式是 `服务体系\鉴证业务\验资\`（反斜杠、结尾带分隔符）；
  用户目录的 `Path` 形如 `服务体系\鉴证业务\验资\/27`。`Path` 不参与知识树显示与物理路径计算
  （物理路径由 `FileService.BuildFolderPath` 按 ID 父链生成），但 `FileDictionaryService.CreateFolder`
  会把它作为子目录 `Path` 的基底，因此改名时需要同步更新子树 `Path`。
- 页面无缓存：主窗口 `ContentArea.Content = new Page()`，每次菜单切换都重建页面；
  `KnowledgeUploadTab` 构造函数里 `LoadTree()` + `LoadData()` 直接读库。所以「立刻反映」不需要事件总线。
- 系统管理根模块为 `008`，现有子模块到 `008012`，菜单可见项 `isListMenu=1`；
  `008012` 的权限授予角色 3、4（全权限）。

## 4. 方案

### 方案 A：左树 + 右侧内联编辑表单（采用）

- 左树完整展示服务体系层级，一级业务大类只读；选中节点后右侧直接编辑名称/排序并保存。
- 新增服务类型/子服务类型由工具栏发起，右侧表单进入「新增」模式，父级只读展示。
- 初始节点带「初始」标记、删除按钮禁用；删除前集中做四类检查。
- 优点：与现有数据形态完全一致（支持任意深度和 Level 为空的历史节点）；批量维护效率高；
  初始节点保护能直观表达。
- 代价：页面代码量比两张表略多；需要自己维护树的刷新与选中恢复。

### 方案 B：左树 + 弹出编辑窗

沿用机构管理等页面的模式，树上选中后用弹窗改名称/排序。结构同样保留，但每次编辑多一层弹窗，
批量维护效率低于 A。仅作为备选。

### 方案 C：上下两张表（服务类型表 / 子服务类型表）

新增/修改最快，但表达不了已有的 Level 4 和 21 个 Level 为空节点，知识树的多层结构会与页面不一致，
后续加深层级要重做。排除。

**结论：采用方案 A。**

## 5. 详细设计

### 5.1 服务层：`QQCPA/Services/ServiceTypeService.cs`（新增）

只处理 `FileType='ServiceSystem'`，与 `FileDictionaryService`（知识库目录）职责分开。
服务层只做数据与业务校验，不做权限判断；权限由页面按模块 `008013` 把关（见 §5.5）。

```csharp
public sealed class ServiceTypeService
{
    List<ServiceTypeNode> GetAll();                 // 全部业务节点快照，按 Level/Sort 排序
    ServiceTypeNode Get(int id);
    int Create(int parentId, string name, short? sort);   // 返回新 ID
    void Update(int id, string name, short? sort);        // 改名/排序；改名时同步子树 Path
    ServiceTypeDeleteCheck CanDelete(int id);              // 供 UI 判断/解释
    void Delete(int id);                                   // 再校验一次，失败抛 InvalidOperationException
    ServiceTypeReferenceCounts CountReferences(int id);    // 四张业务表 + 知识库文件
}
```

返回值是脱离 `DbContext` 的快照类型（实施时定名）：`ServiceTypeNode`（`Id`、`FileType`、`Name`、`ParentId`、
推算后的 `Level`、`Sort`、`Path`、`CreateTime`、`CreateUserId`、`IsLegacy`）、
`ServiceTypeReferenceCounts`（`Projects`、`Reports`、`NumberRules`、`FlowFormTypes`、`KnowledgeFiles`，
以及派生 `Total`/`Any`）、`ServiceTypeDeleteCheck`（`CanDelete` + `Reason`）。
服务内部每个公共方法新建短命上下文，避免页面/测试另开上下文改 `Path` 后读到跟踪缓存里的旧实体。

### 5.2 初始数据保护

在 `FileDictionaryRules` 增加：

```csharp
public static readonly DateTime LegacyServiceCutoff = new(2026, 11, 16);   // 上线日边界
public static bool IsLegacyBusinessNode(SysFileDictionary node) =>
    node != null && IsBusinessNode(node) &&
    (node.CreateTime == null || node.CreateTime < LegacyServiceCutoff);
```

说明：cutoff 取本功能上线日 **2026-11-16**（午夜），即「本功能上线前已存在」一律算初始数据。
这是在「2006 年创建的数据」之外做的**收紧**——现有 2007~2014 年的 26 个节点和 12 个
`CreateTime` 为空的节点也一并保护，因为它们同样是本功能上线前的初始字典数据。
新页面创建的节点 `CreateTime = DateTime.Now`，不受保护。若确需只保护 `YEAR=2006` 的 103 行，
把该判定改成按年份即可，其余设计不变。

- 初始数据中的**服务类型/子服务类型**：不可删除；允许改名/排序，页面在保存前弹确认（改名会影响所有历史项目/报告的显示名）。
- **一级业务大类（Level 1）一律只读**：不可改名、不可改排序、不可删除，仅作为分组显示（与 §2 非目标一致）。
- 新增节点：可改名/排序/删除（仍受引用等检查约束）。

### 5.3 删除校验（按顺序执行，命中即拒绝）

1. 节点存在且 `FileType='ServiceSystem'`。
2. `IsLegacyBusinessNode` → 「初始数据不能删除」。
3. 一级业务大类（有效 Level == 1）→ 「一级业务大类只读」（历史 Level 1 节点会先命中第 2 条，仍报「初始数据」）。
4. 存在任意子节点（包括用户目录 `Folder`）→ 「请先删除其下 N 个子节点」。
5. 业务引用：
   - `Proj_BaseInfo.ServiceTypeID` / `SubServiceTypeID`
   - `Proj_ReportInfo.SunServiceTypeID`
   - `Proj_NumberRule.ServiceTypeID`
   - `Flow_FormType.ServiceTypeID`
   - 任一 > 0 → 「已被 X 个项目 / Y 条报告 / Z 条编号规则 / W 个流程表单引用」。
6. 知识库文件：`File_Management.Path` 等于该节点物理路径（`FileService.BuildFolderPath(id)`）
   或以该路径 + `/` 开头 → 「该节点下还有 N 个知识库文件」。
7. 通过后物理删除节点；若父节点不再有子节点，把父节点 `IsHaveSun` 置 `false`。

`CanDelete` 返回同样的判定结果（`CanDelete` + `Reason`）。页面走点击时校验：用户点删除后调用
`CanDelete`，不通过时直接弹窗显示 `Reason`，通过后再确认是否删除。选中节点时只按「初始」标记
与模块权限决定按钮是否可用，不用 `CanDelete` 预先判断子节点/引用等原因。

### 5.4 新增与修改

**新增**（仅两级）：

- 新增服务类型：父级必须是 `Level=1` 的业务节点。
- 新增子服务类型：父级必须是 `Level=2` 的业务节点。
- 字段：`FileType='ServiceSystem'`、`ParentId=父ID`、`Level=父Level+1`、
  `Path` 始终按根→父链名称重建（`BuildPathFromNames`，即 `服务体系\{各级名称}\`，结尾带分隔符），
  父 `Path` 为空或前缀不一致时同样适用；不使用「父.Path + Name」的拼接法。
  `Sort=同级最大 Sort + 1`（可手填）、`IsHaveSun=false`、`CreateTime=Now`、
  `CreateUserId=Session.CurrentUser?.UserId`。
- 父节点 `IsHaveSun=true`。

**校验**（新增/改名共用）：

- 名称 `Trim()` 后非空，长度 ≤ 50（`FileDictionaryRules.NameMaxLength`）。
- 名称不得包含 `\`、`/` 或控制字符（它们会被拼进 `Path` 或物理路径分隔符）。
- 同一父级下不能重名（忽略大小写与首尾空格；中文按 OrdinalIgnoreCase 比较）。
  重名只和 **`FileType='ServiceSystem'` 的同级节点**比较；用户目录（`Folder`）不参与，
  因为 `EnsureUserFolder` 本来就允许用户目录与业务节点同名，二者是不同命名空间。
- 改名不允许改父级与层级；Level 1 不允许改名/改排序。
- 改名后的 `Path` 更新规则（库里存在 13 个 `Path` 为空的业务节点，以及 4 组父子 `Path`
  前缀不一致、个别末段与 `Name` 不一致的历史数据，不能假设旧前缀一定匹配）：
  1. 被改名节点及其 `ServiceSystem` 子孙：按「根 → 父链名称」重新生成，
     即 `服务体系\一级名\服务类型名\...\`，统一反斜杠且结尾带分隔符；
  2. 其下的用户目录（`Folder`）子孙：取旧业务 `Path` 前缀替换为新业务 `Path` 前缀，
     保留原有 `\/{id}` 后缀，避免改写用户目录既有约定；
  3. 父 `Path` 为空时，从根按名称重建完整父链，而不是只拼一级父名。
  该规则只影响 `Path` 字段；知识树的显示名和物理路径（按 ID 父链生成）都不依赖 `Path`。

### 5.5 页面：`QQCPA/Views/SystemManagement/ServiceTypePage.xaml(.cs)`（新增）

```
┌ [新增服务类型] [新增子服务类型] [删除] [刷新]        搜索:[________]
├────────────────────┬─────────────────────────────────
│ 服务体系            │ 名称:  [审计              ]
│ └ 鉴证业务 初始      │ 上级:  服务体系 / 鉴证业务（只读）
│   ├ 审计 初始        │ 类型:  服务类型（只读）
│   │ ├ 财务报表审计 初始│ 排序:  [ 3 ]
│   │ └ ...
│   └ 验资 初始        │ 创建:  2006-09-02 / uid 30（只读）
│ └ 财务业务 ...      │ 来源:  初始数据（不可删除）
│                    │                  [保存]
└────────────────────┴─────────────────────────────────
```

- 左树只显示 `FileType='ServiceSystem'` 节点（用户目录不在此页）。
- 初始节点在树标题后显示「初始」小标签；选中后右侧「来源」显示「初始数据（不可删除）」，
  删除按钮禁用。
- 工具栏行为：
  - **新增服务类型**：取当前选中节点所属的一级业务大类作为父级；未选中或无法定位一级大类时提示先选大类。
  - **新增子服务类型**：取当前选中节点的二级祖先（当前选中 Level 2 则用它本身；Level 3+ 用其所属服务类型）
    作为父级；无法定位服务类型时提示。
  - **删除**：先调 `CanDelete`，不通过就弹原因；通过则确认后删除。
  - **刷新**：重载树并保持选中。
- 右侧表单：
  - 编辑模式：显示所选节点的名称、上级路径、类型、排序、创建信息、来源；保存时调 `Update`。
  - 新增模式：上级/类型只读，名称/排序可填；保存时调 `Create`。
  - 初始节点保存改名时弹确认：「改名会影响历史项目/报告的显示，确认继续？」。
- 搜索：按名称包含匹配过滤树，保留匹配节点的祖先并展开；清空后恢复全树。
- 保存/删除后：重载树、恢复/定位选中、在工具栏右侧显示结果文字（如「已保存」）。
- 权限：`Session.CanCreate/CanModify/CanDelete("008013")` 控制工具栏与保存按钮；
  无权时禁用并提示（与其他列表页一致）。服务层不重复判权限。
- 为后端直测提供与 UI 相同的公开缝：`CreateForTest/UpdateForTest/DeleteForTest`，
  三个方法都先走同一权限闸门再调服务层；UI 事件处理器也只调用这三个方法。

### 5.6 即时反映

- 知识管理 → 文件搜索 → 上传 Tab：主窗口切页时重建 `FileSearchPage` 与 `KnowledgeUploadTab`，
  构造函数重新 `LoadTree()`，新增/改名/删除立即可见，无需重启或额外事件。
- 项目窗口及项目列表、财务汇总、项目报告等下拉：同样在页面构造时重新查库，回到这些页面即是新数据。
- 不引入全局事件总线。若未来主窗口改为缓存页面，再补 `FileDictionaryChanged` 静态事件即可；
  本期明确不做。

### 5.7 菜单、权限与入口注册

新增 `database/service-type-management-menu.sql`（UTF-8 BOM、幂等）：

```sql
IF NOT EXISTS (SELECT 1 FROM Sys_Module WHERE ModuleID = '008013')
    INSERT INTO Sys_Module
        (ModuleID, ModuleName, ParentModuleID, NavigateUri, isListMenu, isPublic,
         Sort, IconUri, FilePath, isRemoteOpen, CreateTime, CreateUserID)
    VALUES
        ('008013', N'服务类型管理', '008', 'SystemManagement/ServiceTypePage.xaml',
         1, 0, 1012, NULL, NULL, 0, GETDATE(), 211);

-- 权限从 008012（项目编号）复制，保持角色 3、4 的全权限
INSERT INTO Sys_RoleModule (...)
SELECT rm.RoleID, '008013', rm.CanLook, rm.CanCreate, rm.CanModify, rm.CanDelete, rm.CanManage, GETDATE(), 211
FROM Sys_RoleModule rm
WHERE rm.ModuleID = '008012'
  AND NOT EXISTS (SELECT 1 FROM Sys_RoleModule x WHERE x.RoleID = rm.RoleID AND x.ModuleID = '008013');
```

代码侧：

- `MainWindow.ResolvePage` 增加 `"SystemManagement/ServiceTypePage" => new ServiceTypePage()`。
- `MainWindow.ModuleDevExpressIcons` 增加 `["008013"] = "svgimages/icon builder/actions_list.svg"`。
- `QQCPA.UITests/BackendSession.cs` 增加 `public const string ServiceTypeModuleId = "008013";`。

### 5.8 测试：`QQCPA.UITests/ServiceTypeManagementTests.cs`（新增）

后端直测（沿用 `SystemMgmtCrudTests` 的方式，真实登录 + 真实库），唯一名称前缀 `UITEST_STYPE_`，
`Dispose` 清理。

| 用例 | 内容 |
|---|---|
| TC-STYPE-01 | 在 Level 1 下新增服务类型：校验 ParentID / Level=2 / FileType / Path / Sort / 父节点 IsHaveSun |
| TC-STYPE-02 | 在服务类型下新增子服务类型：校验 Level=3、Path 前缀 |
| TC-STYPE-03 | 非法新增：父级为 Level 3、父级是 Folder、空名、超 50 字、同级重名 → 全部拒绝 |
| TC-STYPE-04 | 改名与排序：改名后子树 Path 前缀同步更新；同级重名拒绝 |
| TC-STYPE-05 | 删除新增的无引用叶子 → 成功，父节点 IsHaveSun 回退 |
| TC-STYPE-06 | 删除初始节点（如 ID 5）→ 拒绝，提示初始数据 |
| TC-STYPE-07 | 删除有子节点的服务类型 → 拒绝；先删子节点后可删 |
| TC-STYPE-08 | 删除被项目/报告引用的节点：用临时 `Proj_NumberRule` 行构造引用 → 拒绝并给出数量 |
| TC-STYPE-09 | 删除节点下存在知识库文件：插入临时 `File_Management` 行 → 拒绝 |
| TC-STYPE-10 | 即时反映：新增服务类型后，在 STA 线程构造 `KnowledgeUploadTab`，断言树中存在该名称节点 |
| TC-STYPE-11 | 菜单与权限：`Sys_Module` 存在 `008013`（父 008、菜单可见、NavigateUri 正确），角色 3/4 有授权 |
| TC-STYPE-12 | 权限闸门：切换 `Session` 权限后调用 `CreateForTest/DeleteForTest`，无权限时不写库并抛 `UnauthorizedAccessException` |
| TC-STYPE-13 | 页面冒烟：STA 线程构造 `ServiceTypePage`，调用 `ReloadForTest()` 后树可加载，根项只有虚拟根「服务体系」（1 项） |
| TC-STYPE-14 | 上线日边界回归：把新建服务类型的 `CreateTime` 改成 2026-06-01 后仍判为初始数据，`Delete` 拒绝 |

前置：数据库可用；TC-STYPE-10 需要 STA（沿用 `KnowledgeUploadTabInteractionTests` 的 `RunOnSta`）。
所有测试数据自清理；不修改初始节点。

### 5.9 文件清单

新增：

- `QQCPA/Services/ServiceTypeService.cs`
- `QQCPA/Views/SystemManagement/ServiceTypePage.xaml`
- `QQCPA/Views/SystemManagement/ServiceTypePage.xaml.cs`
- `QQCPA.UITests/ServiceTypeManagementTests.cs`
- `database/service-type-management-menu.sql`

修改：

- `QQCPA/Helpers/FileDictionaryRules.cs`（初始数据判定）
- `QQCPA/MainWindow.xaml.cs`（ResolvePage + 图标映射）
- `QQCPA.UITests/BackendSession.cs`（模块常量）

## 6. 已定决策与留给实现者的部分

### 已定（本次设计拍板）

1. 采用方案 A（左树 + 右侧内联表单）。
2. 初始数据保护按「上线前已存在」判定：`CreateTime is null or < 2026-11-16`（上线日边界），比字面 2006 年更严格。
3. 初始数据中的服务类型/子服务类型允许改名/排序（改名需确认），禁止删除；一级业务大类只读。
4. 新节点只建两级：服务类型挂在 Level 1 下，子服务类型挂在 Level 2 下；
   已有的 Level 4 / Level 为空节点照常显示、可改名，但不从本页新增更深层级。
5. 删除按「初始 → 子节点 → 业务引用 → 知识库文件」顺序拦截。
6. 即时反映依赖页面重建重新读库，不引入事件总线。
7. 模块编号 `008013`，权限从 `008012` 复制。

### 留给实现者

- 页面控件命名、样式细节、图标选择。
- `ServiceTypeService` 内部是直接用 `SageLightDbContext` 还是复用 `FileDictionaryService`（建议独立，避免知识库目录删除规则的耦合）。
- 测试数据的构造方式与清理细节（尤其是引用守卫用例的临时行）。
- 是否需要把「初始」标签做成图标或文字（建议文字，避免字体依赖）。

## 7. Builder check 决议（2026-11-16）

独立评审提出 5 个会影响计划的问题，均已在设计层定掉：

1. **一级业务大类是否可编辑** → **严格只读**。Level 1 不可改名/排序/删除，`Update` 直接拒绝 Level 1；
   这消除了 §5.2 与「一级业务大类管理」非目标的矛盾，也避免一次改名级联整棵 142 节点树。
2. **改名时 `Path` 如何更新（历史数据不一致）** → 采用混合规则：
   业务子孙按「根 → 父链名称」重建；用户目录子孙做旧前缀→新前缀替换、保留 `\/{id}` 后缀；
   父 `Path` 为空时按名称重建完整父链。只改 `Path` 字段，不影响显示名和物理路径。
3. **名称是否允许 `\`、`/`、控制字符** → **拒绝**，并加入校验与测试；否则会污染 `Path`。
4. **同级重名是否包含用户目录** → **不包含**。只校验 `ServiceSystem` 同级节点；
   `Folder` 与业务节点是不同命名空间，`EnsureUserFolder` 本来就允许同名。
5. **权限闸门放在哪一层** → **只放页面层**；服务层保持纯数据服务。为后端直测提供
   `CreateForTest/UpdateForTest/DeleteForTest` 公开缝，三者先过同一权限闸门再调服务层，
   UI 事件处理器复用这三个方法。

### 实施偏差（2026-11-16 收尾记录）

- 服务层返回**快照 DTO**（`ServiceTypeNode` / `ServiceTypeReferenceCounts` / `ServiceTypeDeleteCheck`），
  不直接返回 EF 实体；方法名与校验行为不变（见 §5.1 更新）。
- 测试实际为 14 个：在 §5.8 的 12 个功能用例之外，Task 6 增加 `TC-STYPE-13` 页面冒烟测试
  （构造 `ServiceTypePage` + `ReloadForTest()`），验证 XAML/依赖注入可加载、树能建出来；
  终审修复波增加 `TC-STYPE-14`，回归上线日边界（2026-06-01 建立的节点仍受初始数据保护）。
- 计划 Task 6 的类型标签原先写成「Level 2 → 服务类型，其余 → 子服务类型」，已更正为
  「Level 1 → 业务大类、Level 2 → 服务类型、其余 → 子服务类型」，与实现一致。
- 新增节点的 `Path`：§5.4 原写「`Path=父.Path + Name`（父 `Path` 为空时按 `服务体系\{父名}\` 兜底）」，
  但实现（`ServiceTypeService.Create`）始终调用 `BuildPathFromNames` 按根→父链名称重建，
  父链中任一 `Path` 为空或前缀不一致都不影响。原兜底法的两种失败不同：父 `Path` 为空时连
  Level 1 段一起丢掉、得到更短路径；父 `Path` 非空但前缀不一致时保留了 Level 1 段，
  但仍会拼出错误前缀。§5.4 已按实现更正。
