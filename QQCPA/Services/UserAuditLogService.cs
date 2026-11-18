using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 用户日志（操作审计）核心构建器。
///
/// 负责“从 EF 变更跟踪器生成可读摘要”（<see cref="BuildLogs"/>）、抑制作用域
/// （<see cref="Suppress"/>）、保存后的日志落库（<see cref="WriteLogs"/>）与显式汇总写入
/// （<see cref="WriteExplicit"/>）；保存拦截本身在 <c>SageLightDbContext</c> 的四个
/// <c>SaveChanges</c> 覆写中完成。
///
/// 规则严格对齐 Spec §2–§3：实体目录、排除名单、展示字段、中文属性名、敏感字段脱敏、
/// 值/内容截断，以及按 <c>(ModuleName, EntityName, WorkType)</c> 聚合。
/// </summary>
public static class UserAuditLogService
{
    /// <summary>审计总开关。测试引导默认置 false，避免测试保存污染真实日志。</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>抑制作用域深度（AsyncLocal，跨异步调用保持；嵌套安全）。</summary>
    private static readonly AsyncLocal<int> SuppressDepth = new();

    private sealed class SuppressScope : IDisposable
    {
        private bool _disposed;

        public SuppressScope() => SuppressDepth.Value++;

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            SuppressDepth.Value--;
        }
    }

    /// <summary>
    /// 在作用域内拦截器不自动写日志，由调用方在操作完成后写一条业务语义汇总
    /// （批量导入、软删除等）。可安全嵌套。
    /// </summary>
    public static IDisposable Suppress() => new SuppressScope();

    // ---------------------------------------------------------------------
    // 实体目录（Spec §3）：未命中的实体回退为 ("系统数据", 类型名)。
    // ---------------------------------------------------------------------
    private static readonly Dictionary<Type, (string ModuleName, string EntityName)> EntityCatalog = new()
    {
        [typeof(CustOrganization)] = ("客户信息", "客户"),
        [typeof(CustConnectionPerson)] = ("客户信息", "联系人"),
        [typeof(CustChannel)] = ("销售渠道", "销售渠道"),
        [typeof(ContractBaseInfo)] = ("合同信息", "合同"),
        [typeof(ContractPayable)] = ("合同信息", "合同应付款"),
        [typeof(ContractReceiveable)] = ("合同信息", "合同应收款"),
        [typeof(ContractNumberRule)] = ("项目编号", "合同编号规则"),
        [typeof(BankAccount)] = ("财务总表", "银行账户"),
        [typeof(ProjBaseInfo)] = ("项目信息", "项目"),
        [typeof(ProjTaskInfo)] = ("项目信息", "任务"),
        [typeof(ProjTaskRecord)] = ("项目信息", "任务记录"),
        [typeof(ProjWorkPlan)] = ("项目信息", "工作计划"),
        [typeof(ProjReportInfo)] = ("项目报告", "报告"),
        [typeof(ProjSignReport)] = ("项目报告", "签约报告"),
        [typeof(ProjNumberRule)] = ("项目编号", "项目编号规则"),
        [typeof(ProjTaskType)] = ("任务管理", "任务类型"),
        [typeof(FinaRealCollection)] = ("收款管理", "实收款项"),
        [typeof(FinaHasReceived)] = ("收款管理", "已收记录"),
        [typeof(FinaRealPayable)] = ("付款管理", "实付款项"),
        [typeof(FinaHasPayable)] = ("付款管理", "已付记录"),
        [typeof(FinaInvoice)] = ("发票管理", "发票"),
        [typeof(FinaInvoiceDetail)] = ("发票管理", "发票明细"),
        [typeof(FinaInvoiceReversal)] = ("发票冲销", "冲销记录"),
        [typeof(FinaContractAccountReceiveable)] = ("财务总表", "合同收款"),
        [typeof(FlowBaseInfo)] = ("工作流管理", "流程"),
        [typeof(FlowFormType)] = ("工作流管理", "表单"),
        [typeof(FlowNode)] = ("工作流管理", "节点"),
        [typeof(FlowDealTransation)] = ("工作流管理", "处理"),
        [typeof(FlowOpinion)] = ("工作流管理", "意见"),
        [typeof(PersDailyReport)] = ("人员管理", "日报"),
        [typeof(PersEmployInfo)] = ("人员管理", "人员信息"),
        [typeof(PersPositionChange)] = ("人员管理", "职位变迁"),
        [typeof(SysInformation)] = ("通知通告", "通知"),
        [typeof(SysUser)] = ("用户管理", "用户"),
        [typeof(SysUserRole)] = ("用户管理", "用户角色"),
        [typeof(SysPosition)] = ("用户管理", "职位"),
        [typeof(SysRole)] = ("角色管理", "角色"),
        [typeof(SysRoleModule)] = ("权限管理", "角色权限"),
        [typeof(SysModule)] = ("权限管理", "模块"),
        [typeof(SysOrganization)] = ("部门管理", "部门"),
        [typeof(SysInstitution)] = ("机构管理", "机构"),
        [typeof(SysDictionary)] = ("字典管理", "字典"),
        [typeof(SysProjectDictionary)] = ("字典管理", "项目字典"),
        [typeof(SysReferenceNumber)] = ("其他管理", "文号"),
        [typeof(SysFileDictionary)] = ("服务类型管理", "服务类型"),
    };

    // ---------------------------------------------------------------------
    // 排除名单（Spec §3）：群聊 / 文件 / 消息已读 / 日志与导入批次 / 系统临时。
    // SysFileDictionary 的 Folder 行由 Include 谓词单独排除。
    // ---------------------------------------------------------------------
    private static readonly HashSet<Type> ExcludedTypes = new()
    {
        // 群聊
        typeof(ProjChatMessage), typeof(ProjGroupMember), typeof(ProjUploadTask),
        // 文件
        typeof(FileManagement), typeof(PersFileDictionary),
        // 消息 / 已读
        typeof(SysMessage), typeof(SysMessageBoard), typeof(MessageReadStatus),
        typeof(ProjMessageReadStatus), typeof(SysInformationDetail),
        // 日志 / 批次
        typeof(SysUserLog), typeof(SysPerformanceBatchLog), typeof(SysPerformanceBatchLogDetail),
        typeof(SysRealCollectionImportBatch), typeof(SysRealCollectionImportBatchDetail),
        typeof(SysRealPayableImportBatch), typeof(SysRealPayableImportBatchDetail),
        typeof(ProjModifyReportLog),
        // 系统 / 临时
        typeof(SysUsbtoken), typeof(SysUserDingTalk), typeof(FinNumberSequence), typeof(TempPay),
        // 查询汇总 DTO
        typeof(ProFinanceSummaryRow),
    };

    /// <summary>展示字段候选顺序（Spec §2）。实体不存在该属性时跳过。</summary>
    private static readonly string[] DisplayCandidates =
    {
        "Name", "ProjectName", "ContractName", "CustomerName", "Title", "LoginName",
        "InvoiceNumber", "Number", "Code", "AccountName", "Description",
    };

    /// <summary>系统字段不参与“实际变化字段”列表。</summary>
    private static readonly HashSet<string> SystemProperties = new(StringComparer.Ordinal)
    {
        "CreateTime", "CreateUserId", "ModifyTime", "ModifyUserId",
        "UpdateTime", "UpdateUserId", "IsOnline", "UserGuid", "TransationGuid",
    };

    /// <summary>常用属性名 → 中文名（未命中时使用原属性名）。</summary>
    private static readonly Dictionary<string, string> FieldLabels = new(StringComparer.Ordinal)
    {
        ["Name"] = "名称",
        ["Title"] = "标题",
        ["Status"] = "状态",
        ["Amount"] = "金额",
        ["Description"] = "说明",
        ["Sort"] = "排序",
        ["ParentId"] = "上级ID",
        ["BeginTime"] = "开始时间",
        ["EndTime"] = "结束时间",
        ["CompleteTime"] = "完成时间",
        ["LoginName"] = "登录名",
        ["Phone"] = "电话",
        ["CellPhone"] = "手机",
        ["Email"] = "邮箱",
        ["Remark"] = "备注",
        ["IsPerformance"] = "绩效",
        ["IsHaveSun"] = "有子节点",
    };

    private const int MaxFieldValueLength = 30;
    private const int MaxContentLength = 500;
    private const int MaxModifiedFields = 3;

    private sealed class Capture
    {
        public string ModuleName;
        public string EntityName;
        public string Operation;
        public string DisplayLabel;
        public string DisplayValue;
        public readonly List<string> Diffs = new();
    }

    /// <summary>
    /// 从变更跟踪器生成待写入的日志实体（只构建、不保存）。
    /// 总开关关闭、处于抑制作用域、或未登录时返回空列表。
    /// </summary>
    public static List<SysUserLog> BuildLogs(SageLightDbContext db)
    {
        var result = new List<SysUserLog>();
        try
        {
            if (!Enabled || SuppressDepth.Value > 0 || Session.CurrentUser == null) return result;

            var user = Session.CurrentUser;
            var captures = new List<Capture>();

            foreach (var entry in db.ChangeTracker.Entries())
            {
                if (entry.State != EntityState.Added
                    && entry.State != EntityState.Modified
                    && entry.State != EntityState.Deleted)
                    continue;

                var type = entry.Metadata.ClrType;
                if (IsExcluded(type)) continue;

                // 文件字典只记业务服务类型（ServiceSystem）；Folder（用户目录）不记。
                if (type == typeof(SysFileDictionary)
                    && !string.Equals(GetPropertyValue(entry, "FileType") as string,
                        "ServiceSystem", StringComparison.OrdinalIgnoreCase))
                    continue;

                var capture = CaptureEntry(entry);
                if (capture != null) captures.Add(capture);
            }

            if (captures.Count == 0) return result;

            // 聚合键 (ModuleName, EntityName, WorkType)。GroupBy 保留首次出现顺序。
            foreach (var group in captures.GroupBy(c => new { c.ModuleName, c.EntityName, c.Operation }))
            {
                var items = group.ToList();
                var first = items[0];
                var content = BuildContent(first, items, items.Count);

                result.Add(new SysUserLog
                {
                    UserId = user.UserId,
                    ModuleName = Truncate(first.ModuleName, 50),
                    WorkType = Truncate(first.Operation, 50),
                    WorkContent = Truncate(content, MaxContentLength),
                    CreateTime = DateTime.Now,
                    CreateUserId = user.UserId,
                });
            }

            return result;
        }
        catch (Exception ex)
        {
            // 审计是旁路：反射/属性访问等意外异常绝不能影响业务保存。
            Trace.TraceError($"用户审计日志构建失败：{ex.GetType().Name}: {ex.Message}");
            return new List<SysUserLog>();
        }
    }

    /// <summary>
    /// 在业务保存完成后写入审计行。写入失败时回滚（分离）新增的日志实体，
    /// 绝不让审计失败冒泡到调用方；<paramref name="save"/> 必须调用 <c>base.SaveChanges</c>，
    /// 否则会递归进入拦截器。
    /// </summary>
    public static void WriteLogs(SageLightDbContext db, IReadOnlyList<SysUserLog> logs, Func<int> save)
    {
        if (logs.Count == 0) return;
        try
        {
            db.SysUserLogs.AddRange(logs);
            save();
        }
        catch (Exception ex)
        {
            Trace.TraceError($"用户审计日志写入失败：{ex.GetType().Name}: {ex.Message}");
            foreach (var log in logs) db.Entry(log).State = EntityState.Detached;
        }
    }

    /// <summary>
    /// 显式写入一条业务语义日志（批量导入、软删除等操作的汇总）。
    /// 不检查抑制深度：调用方常在抑制作用域内主动写这条汇总。
    /// </summary>
    public static void WriteExplicit(string moduleName, string operation, string entityName, string content)
    {
        if (!Enabled || Session.CurrentUser == null) return;
        try
        {
            using var db = new SageLightDbContext();
            db.SysUserLogs.Add(new SysUserLog
            {
                UserId = Session.CurrentUser.UserId,
                ModuleName = Truncate(moduleName, 50),
                WorkType = Truncate(operation, 50),
                WorkContent = Truncate($"{operation} {entityName}：{content}", MaxContentLength),
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser.UserId
            });
            db.SaveChanges();
        }
        catch (Exception ex)
        {
            // 显式审计日志失败不得影响已提交的业务操作
            Trace.TraceError($"显式审计日志写入失败：{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static string BuildContent(Capture first, List<Capture> items, int count)
    {
        var operation = first.Operation;

        if (operation == "修改")
        {
            if (count == 1)
                return $"修改 {first.EntityName}：{string.Join("；", first.Diffs)}";

            var multiDiffs = items.SelectMany(i => i.Diffs).Where(d => !string.IsNullOrEmpty(d));
            return $"修改 {first.EntityName} {count} 条：{string.Join("；", multiDiffs)}";
        }

        if (count == 1)
            return $"{operation} {first.EntityName}：{first.DisplayLabel}={first.DisplayValue}";

        var values = string.Join("、", items.Select(i => i.DisplayValue));
        return $"{operation} {first.EntityName} {count} 条：{values}";
    }

    private static Capture CaptureEntry(EntityEntry entry)
    {
        var type = entry.Metadata.ClrType;
        var (moduleName, entityName) = EntityCatalog.TryGetValue(type, out var meta)
            ? meta
            : ("系统数据", type.Name);

        var capture = new Capture
        {
            ModuleName = moduleName,
            EntityName = entityName,
        };

        switch (entry.State)
        {
            case EntityState.Added:
                capture.Operation = "新增";
                (capture.DisplayLabel, capture.DisplayValue) = GetDisplay(entry);
                return capture;

            case EntityState.Deleted:
                capture.Operation = "删除";
                (capture.DisplayLabel, capture.DisplayValue) = GetDisplay(entry);
                return capture;

            case EntityState.Modified:
                capture.Operation = "修改";
                if (!CollectDiffs(entry, capture.Diffs)) return null;
                (capture.DisplayLabel, capture.DisplayValue) = GetDisplay(entry);
                return capture;

            default:
                return null;
        }
    }

    /// <summary>
    /// 收集实际变化的非系统字段（最多 3 个）。返回 false 表示没有任何可记录变化。
    /// 敏感字段只输出“密码已修改”，绝不输出值。
    /// </summary>
    private static bool CollectDiffs(EntityEntry entry, List<string> diffs)
    {
        var hasChange = false;
        var passwordNoted = false;
        var listed = 0;

        foreach (var property in entry.Metadata.GetProperties())
        {
            var propertyEntry = entry.Property(property.Name);
            if (!propertyEntry.IsModified) continue;

            var name = property.Name;
            if (SystemProperties.Contains(name)) continue;
            if (property.ClrType == typeof(byte[])) continue;

            var oldValue = propertyEntry.OriginalValue;
            var newValue = propertyEntry.CurrentValue;
            if (IsSameValue(oldValue, newValue)) continue;

            hasChange = true;

            // 敏感字段优先识别，且不占用 3 个字段的展示上限：即使前面已列满，
            // 也必须留下“密码已修改”的痕迹（绝不输出值）。
            if (IsSensitive(name))
            {
                if (!passwordNoted)
                {
                    diffs.Add("密码已修改");
                    passwordNoted = true;
                }
                continue;
            }

            if (listed >= MaxModifiedFields) continue;

            diffs.Add($"{FieldLabel(name)} {FormatValue(oldValue)}→{FormatValue(newValue)}");
            listed++;
        }

        return hasChange;
    }

    /// <summary>展示字段：候选顺序中第一个非空字符串；否则回退主键。</summary>
    private static (string Label, string Value) GetDisplay(EntityEntry entry)
    {
        foreach (var candidate in DisplayCandidates)
        {
            if (entry.Metadata.FindProperty(candidate) == null) continue;
            if (entry.Property(candidate).CurrentValue is string text && !string.IsNullOrWhiteSpace(text))
                return (FieldLabel(candidate), Truncate(text, MaxFieldValueLength));
        }

        var key = entry.Metadata.FindPrimaryKey()?.Properties.FirstOrDefault();
        if (key != null)
            return (FieldLabel(key.Name), FormatValue(entry.Property(key.Name).CurrentValue));

        return ("ID", "(空)");
    }

    private static object GetPropertyValue(EntityEntry entry, string propertyName)
    {
        if (entry.Metadata.FindProperty(propertyName) == null) return null;
        return entry.Property(propertyName).CurrentValue;
    }

    private static bool IsExcluded(Type type)
    {
        if (ExcludedTypes.Contains(type)) return true;

        // 查询 DTO / 视图（无增删改）：所有 *ListRow、View*。
        var name = type.Name;
        return name.EndsWith("ListRow", StringComparison.Ordinal)
            || name.StartsWith("View", StringComparison.Ordinal);
    }

    private static bool IsSensitive(string propertyName) =>
        propertyName.Contains("Password", StringComparison.OrdinalIgnoreCase)
        || propertyName.Contains("Pwd", StringComparison.OrdinalIgnoreCase)
        || propertyName.Contains("Token", StringComparison.OrdinalIgnoreCase)
        || propertyName.Contains("Secret", StringComparison.OrdinalIgnoreCase);

    private static bool IsSameValue(object oldValue, object newValue)
    {
        if (oldValue == null && newValue == null) return true;
        if (oldValue == null || newValue == null) return false;
        return Equals(oldValue, newValue);
    }

    /// <summary>值格式：DateTime → yyyy-MM-dd HH:mm；bool → 是/否；null → (空)；单值截断 30 字符。</summary>
    private static string FormatValue(object value)
    {
        if (value == null) return "(空)";

        string text;
        if (value is DateTime dateTime)
            text = dateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        else if (value is bool boolean)
            text = boolean ? "是" : "否";
        else
            text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";

        return Truncate(text, MaxFieldValueLength);
    }

    /// <summary>截断到 max 字符；超出时保留 max-1 个字符并追加“…”（结果长度不超过 max）。</summary>
    private static string Truncate(string value, int max)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= max) return value;
        return value.Substring(0, max - 1) + "…";
    }

    private static string FieldLabel(string propertyName) =>
        FieldLabels.TryGetValue(propertyName, out var label) ? label : propertyName;
}
