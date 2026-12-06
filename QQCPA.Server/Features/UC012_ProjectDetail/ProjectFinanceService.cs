using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC012_ProjectDetail;

/// <summary>应收列表行（列口径复刻 WPF ReceiveableTabControl：编号/内容/项目/金额/起止时间/收款类型/说明）。</summary>
public sealed record ReceivableRow(
    int ReceiveableId,
    string Number,
    string Title,
    string ProjectName,
    decimal? Amount,
    string TypeName,
    DateTime? BeginTime,
    DateTime? EndTime,
    string Description);

/// <summary>应付列表行（编号/内容/金额/付款类型/付款方式/说明）。</summary>
public sealed record PayableRow(
    int PayableId,
    string Number,
    string Title,
    decimal? Amount,
    string TypeName,
    string WayName,
    string Description);

/// <summary>已收列表行（编号/内容/金额/收款日期/起止时间/说明）。</summary>
public sealed record HasReceivedRow(
    int HasReceivedId,
    string Number,
    string Title,
    decimal? Amount,
    DateTime? ReceivedDate,
    DateTime? BeginTime,
    DateTime? EndTime,
    string Description);

/// <summary>已付列表行（编号/内容/金额/付款日期/付款类型/说明）。</summary>
public sealed record HasPayableRow(
    int HasPayableId,
    string Number,
    string Title,
    decimal? Amount,
    DateTime? HasPayableDate,
    string TypeName,
    string Description);

/// <summary>已开发票列表行（发票项目/金额/状态/发票号/发票代码/收款单位/申请时间）。</summary>
public sealed record InvoiceRow(
    int InvoiceId,
    string Title,
    decimal? Amount,
    string StatusText,
    string InvoiceNumber,
    string InvoiceCode,
    string CompanyName,
    DateTime? CreateTime);

/// <summary>编辑表单用的下拉项。</summary>
public sealed record FinanceOption(int Value, string Text);

/// <summary>应收保存输入。</summary>
public sealed record ReceivableInput(
    int ReceiveableId,
    int? ProjectId,
    string? Title,
    decimal? Amount,
    short? ReceiveableType,
    DateTime? BeginTime,
    DateTime? EndTime,
    string? Description);

/// <summary>应付保存输入。</summary>
public sealed record PayableInput(
    int PayableId,
    int? ProjectId,
    string? Title,
    decimal? Amount,
    short? AccountPayableType,
    short? AccountPayableWay,
    string? Description);

public enum FinanceSaveStatus { Ok, Denied, ValidationError, NotFound }

public sealed record FinanceSaveResult(FinanceSaveStatus Status, string? Error, int Id);

/// <summary>删除结果：Error 为空 = 成功。</summary>
public sealed record FinanceDeleteResult(bool Success, string? Error);

/// <summary>财务记录类型，决定编号前缀（YS/SK/YF/FK）。移植 WPF FinanceRecordKind。</summary>
public enum FinanceRecordKind { Receiveable, HasReceived, Payable, HasPayable }

/// <summary>
/// 项目详情页五个财务页签（移植 WPF Controls\Finance\*TabControl + ContractFinanceService）。
/// 模块码复刻 WPF ApplyFinanceTabPermissions/页内按钮判定：
/// 应收 002002002、应付 002002003（页签可见 004004）、已收 002002004、已开发票 002002006。
/// 财务数据挂在合同上（同合同多项目共享），与 WPF BindFinanceTabs 同口径。
/// </summary>
public sealed class ProjectFinanceService
{
    /// <summary>Sys_FileDictionary 中「财务服务」的服务类型编号（Level 2）：应收必须填写起止时间。</summary>
    public const int FinancialServiceTypeId = 68;

    private readonly SageLightDbContext _db;

    public ProjectFinanceService(SageLightDbContext db) => _db = db;

    // ---- 列表 ----

    public async Task<List<ReceivableRow>> ListReceivablesAsync(int projectId)
    {
        var contractId = await GetContractIdAsync(projectId);
        if (contractId is null or 0) return new List<ReceivableRow>();

        var rows = await _db.ContractReceiveables.AsNoTracking()
            .Where(r => r.ContractId == contractId)
            .OrderByDescending(r => r.CreateTime)
            .ThenByDescending(r => r.ReceiveableId)
            .Select(r => new { r.ReceiveableId, r.ReceiveableNumber, r.Title, r.ProjectId, r.Amount, r.ReceiveableType, r.BeginTime, r.EndTime, r.Description })
            .ToListAsync();
        if (rows.Count == 0) return new List<ReceivableRow>();

        var typeNames = await GetDictionaryNamesAsync("Fina_RealCollection", "RealCollectionType");
        var projectNames = await BuildProjectNameMapAsync(rows.Select(r => r.ProjectId));

        return rows.Select(r => new ReceivableRow(
            r.ReceiveableId,
            r.ReceiveableNumber ?? "",
            r.Title ?? "",
            r.ProjectId is int pid ? projectNames.GetValueOrDefault(pid, "") : "",
            r.Amount,
            r.ReceiveableType is short type ? typeNames.GetValueOrDefault(type, "") : "",
            r.BeginTime,
            r.EndTime,
            r.Description ?? "")).ToList();
    }

    public async Task<List<PayableRow>> ListPayablesAsync(int projectId)
    {
        var contractId = await GetContractIdAsync(projectId);
        if (contractId is null or 0) return new List<PayableRow>();

        var rows = await _db.ContractPayables.AsNoTracking()
            .Where(p => p.ContractId == contractId)
            .OrderByDescending(p => p.CreateTime)
            .ThenByDescending(p => p.PayableId)
            .Select(p => new { p.PayableId, p.PayableNumber, p.Title, p.Amount, p.AccountPayableType, p.AccountPayableWay, p.Description })
            .ToListAsync();
        if (rows.Count == 0) return new List<PayableRow>();

        var typeNames = await GetDictionaryNamesAsync("Fina_HasPayableType", "HasPayableType");
        var wayNames = await GetDictionaryNamesAsync("Fina_RealCollection", "RealCollectionType");

        return rows.Select(p => new PayableRow(
            p.PayableId,
            p.PayableNumber ?? "",
            p.Title ?? "",
            p.Amount,
            p.AccountPayableType is short type ? typeNames.GetValueOrDefault(type, "") : "",
            p.AccountPayableWay is short way ? wayNames.GetValueOrDefault(way, "") : "",
            p.Description ?? "")).ToList();
    }

    public async Task<List<HasReceivedRow>> ListHasReceivedAsync(int projectId)
    {
        var contractId = await GetContractIdAsync(projectId);
        if (contractId is null or 0) return new List<HasReceivedRow>();

        return await _db.FinaHasReceiveds.AsNoTracking()
            .Where(h => h.ContractId == contractId)
            .OrderByDescending(h => h.CreateTime)
            .ThenByDescending(h => h.HasReceivedId)
            .Select(h => new HasReceivedRow(
                h.HasReceivedId,
                h.HasReceivedNumber ?? "",
                h.Title ?? "",
                h.Amount,
                h.PaymentsReceivedDate,
                h.BeginTime,
                h.EndTime,
                h.Description ?? ""))
            .ToListAsync();
    }

    public async Task<List<HasPayableRow>> ListHasPayablesAsync(int projectId)
    {
        var contractId = await GetContractIdAsync(projectId);
        if (contractId is null or 0) return new List<HasPayableRow>();

        var rows = await _db.FinaHasPayables.AsNoTracking()
            .Where(h => h.ContractId == contractId)
            .OrderByDescending(h => h.CreateTime)
            .ThenByDescending(h => h.HasPayableId)
            .Select(h => new { h.HasPayableId, h.HasPayableNumber, h.Title, h.Amount, h.HasPayableDate, h.HasPayableType, h.Description })
            .ToListAsync();
        if (rows.Count == 0) return new List<HasPayableRow>();

        var typeNames = await GetDictionaryNamesAsync("Fina_HasPayableType", "HasPayableType");

        return rows.Select(h => new HasPayableRow(
            h.HasPayableId,
            h.HasPayableNumber ?? "",
            h.Title ?? "",
            h.Amount,
            h.HasPayableDate,
            h.HasPayableType is short type ? typeNames.GetValueOrDefault(type, "") : "",
            h.Description ?? "")).ToList();
    }

    public async Task<List<InvoiceRow>> ListInvoicesAsync(int projectId)
    {
        var contractId = await GetContractIdAsync(projectId);
        if (contractId is null or 0) return new List<InvoiceRow>();

        return await _db.FinaInvoices.AsNoTracking()
            .Where(i => i.ContractId == contractId)
            .OrderByDescending(i => i.CreateTime)
            .ThenByDescending(i => i.InvoiceId)
            .Select(i => new InvoiceRow(
                i.InvoiceId,
                i.Title ?? "",
                i.Amount,
                InvoiceStatusText(i.Status),
                i.InvoiceNumber ?? "",
                i.InvoiceCode ?? "",
                i.CompanyName ?? "",
                i.CreateTime))
            .ToListAsync();
    }

    // ---- 编辑回填 ----

    public async Task<ContractReceiveable?> GetReceivableAsync(int receiveableId)
        => await _db.ContractReceiveables.AsNoTracking()
            .FirstOrDefaultAsync(r => r.ReceiveableId == receiveableId);

    public async Task<ContractPayable?> GetPayableAsync(int payableId)
        => await _db.ContractPayables.AsNoTracking()
            .FirstOrDefaultAsync(p => p.PayableId == payableId);

    // ---- 编辑下拉数据 ----

    /// <summary>收款类型（应收类型/应付付款方式共用字典）。</summary>
    public async Task<List<FinanceOption>> GetReceiveableTypesAsync() =>
        (await GetDictionaryAsync("Fina_RealCollection", "RealCollectionType"))
        .Select(d => new FinanceOption(d.DictionaryId, d.Name)).ToList();

    /// <summary>付款类型（应付/已付共用字典）。</summary>
    public async Task<List<FinanceOption>> GetPayableTypesAsync() =>
        (await GetDictionaryAsync("Fina_HasPayableType", "HasPayableType"))
        .Select(d => new FinanceOption(d.DictionaryId, d.Name)).ToList();

    /// <summary>同合同下的项目（应收/应付表单的项目下拉）。</summary>
    public async Task<List<FinanceOption>> GetContractProjectsAsync(int projectId)
    {
        var contractId = await GetContractIdAsync(projectId);
        if (contractId is null or 0) return new List<FinanceOption>();
        return await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ContractId == contractId)
            .OrderBy(p => p.ProjectId)
            .Select(p => new FinanceOption(p.ProjectId, p.Name))
            .ToListAsync();
    }

    /// <summary>当前项目是否「财务服务」类型（决定应收是否强制起止时间）。</summary>
    public async Task<bool> IsFinancialServiceTypeAsync(int projectId)
        => await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => (int?)p.ServiceTypeId)
            .FirstOrDefaultAsync() == FinancialServiceTypeId;

    // ---- CRUD（应收/应付，移植 ContractFinanceService；服务层兜底校验权限） ----

    public async Task<FinanceSaveResult> SaveReceivableAsync(
        int projectId, ReceivableInput input, PermissionService permissions, int userId)
    {
        if (input.ReceiveableId == 0 && !permissions.CanCreate("002002002"))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有新增应收信息的权限。", 0);
        if (input.ReceiveableId > 0 && !permissions.CanModify("002002002"))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改应收信息的权限。", 0);

        var contractId = await GetContractIdAsync(projectId) ?? 0;
        if (contractId == 0) return new FinanceSaveResult(FinanceSaveStatus.NotFound, "项目没有关联合同。", 0);

        var requirePeriod = await IsFinancialServiceTypeAsync(projectId);
        var validation = ValidateReceivable(input.Title, input.Amount, input.ProjectId,
            input.BeginTime, input.EndTime, requirePeriod);
        if (validation is not null) return new FinanceSaveResult(FinanceSaveStatus.ValidationError, validation, 0);

        if (input.ReceiveableId <= 0)
        {
            var item = new ContractReceiveable
            {
                ContractId = contractId,
                ProjectId = input.ProjectId,
                Title = input.Title,
                Amount = input.Amount,
                ReceiveableType = input.ReceiveableType,
                BeginTime = input.BeginTime,
                EndTime = input.EndTime,
                Description = input.Description,
                CreateTime = DateTime.Now,
                CreateUserId = userId,
                ReceiveableNumber = await NextFinanceNumberAsync(FinanceRecordKind.Receiveable)
            };
            _db.ContractReceiveables.Add(item);
            await _db.SaveChangesAsync();
            return new FinanceSaveResult(FinanceSaveStatus.Ok, null, item.ReceiveableId);
        }

        var entity = await _db.ContractReceiveables.FindAsync(input.ReceiveableId);
        if (entity is null) return new FinanceSaveResult(FinanceSaveStatus.NotFound, "应收信息不存在。", 0);

        entity.ContractId = contractId;
        entity.ProjectId = input.ProjectId;
        entity.Title = input.Title;
        entity.Amount = input.Amount;
        entity.BeginTime = input.BeginTime;
        entity.EndTime = input.EndTime;
        entity.ReceiveableType = input.ReceiveableType;
        entity.Description = input.Description;
        entity.ChangeUserId = userId;
        await _db.SaveChangesAsync();
        return new FinanceSaveResult(FinanceSaveStatus.Ok, null, entity.ReceiveableId);
    }

    public async Task<FinanceDeleteResult> DeleteReceivableAsync(int receiveableId, PermissionService permissions)
    {
        if (!permissions.CanDelete("002002002"))
            return new FinanceDeleteResult(false, "没有删除应收信息的权限。");

        var entity = await _db.ContractReceiveables.FindAsync(receiveableId);
        if (entity is null) return new FinanceDeleteResult(false, "应收信息不存在");
        // 删除被已收记录的存在性拦截（复刻老系统 CanDeleteProcedure）
        if (await _db.FinaHasReceiveds.AsNoTracking().AnyAsync(h => h.ContractId == entity.ContractId))
            return new FinanceDeleteResult(false, "该应收信息已被使用，不能删除");

        _db.ContractReceiveables.Remove(entity);
        await _db.SaveChangesAsync();
        return new FinanceDeleteResult(true, null);
    }

    public async Task<FinanceSaveResult> SavePayableAsync(
        int projectId, PayableInput input, PermissionService permissions, int userId)
    {
        if (input.PayableId == 0 && !permissions.CanCreate("002002003"))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有新增应付信息的权限。", 0);
        if (input.PayableId > 0 && !permissions.CanModify("002002003"))
            return new FinanceSaveResult(FinanceSaveStatus.Denied, "没有修改应付信息的权限。", 0);

        var contractId = await GetContractIdAsync(projectId) ?? 0;
        if (contractId == 0) return new FinanceSaveResult(FinanceSaveStatus.NotFound, "项目没有关联合同。", 0);

        var validation = ValidatePayable(input.Title, input.Amount);
        if (validation is not null) return new FinanceSaveResult(FinanceSaveStatus.ValidationError, validation, 0);

        if (input.PayableId <= 0)
        {
            var item = new ContractPayable
            {
                ContractId = contractId,
                ProjectId = input.ProjectId,
                Title = input.Title,
                Amount = input.Amount,
                AccountPayableType = input.AccountPayableType,
                AccountPayableWay = input.AccountPayableWay,
                Description = input.Description,
                CreateTime = DateTime.Now,
                CreateUserId = userId,
                PayableNumber = await NextFinanceNumberAsync(FinanceRecordKind.Payable)
            };
            _db.ContractPayables.Add(item);
            await _db.SaveChangesAsync();
            return new FinanceSaveResult(FinanceSaveStatus.Ok, null, item.PayableId);
        }

        var entity = await _db.ContractPayables.FindAsync(input.PayableId);
        if (entity is null) return new FinanceSaveResult(FinanceSaveStatus.NotFound, "应付信息不存在。", 0);

        entity.ContractId = contractId;
        entity.ProjectId = input.ProjectId;
        entity.Title = input.Title;
        entity.Amount = input.Amount;
        entity.AccountPayableType = input.AccountPayableType;
        entity.AccountPayableWay = input.AccountPayableWay;
        entity.Description = input.Description;
        await _db.SaveChangesAsync();
        return new FinanceSaveResult(FinanceSaveStatus.Ok, null, entity.PayableId);
    }

    public async Task<FinanceDeleteResult> DeletePayableAsync(int payableId, PermissionService permissions)
    {
        if (!permissions.CanDelete("002002003"))
            return new FinanceDeleteResult(false, "没有删除应付信息的权限。");

        var entity = await _db.ContractPayables.FindAsync(payableId);
        if (entity is null) return new FinanceDeleteResult(false, "应付信息不存在");
        if (entity.ContractId is int contractId
            && await _db.FinaHasPayables.AsNoTracking().AnyAsync(h => h.ContractId == contractId))
            return new FinanceDeleteResult(false, "该应付信息已被使用，不能删除");

        _db.ContractPayables.Remove(entity);
        await _db.SaveChangesAsync();
        return new FinanceDeleteResult(true, null);
    }

    // ---- 内部 ----

    private static string? ValidateReceivable(string? title, decimal? amount, int? projectId,
        DateTime? beginTime, DateTime? endTime, bool requirePeriod)
    {
        if (string.IsNullOrWhiteSpace(title)) return "请填写应收内容";
        if (amount == null) return "请填写金额";
        if (amount < 0) return "金额不能小于 0";
        if (projectId == null) return "请选择项目";
        if (requirePeriod && (beginTime == null || endTime == null))
            return "财务服务项目的应收信息必须填写开始时间和结束时间";
        return null;
    }

    private static string? ValidatePayable(string? title, decimal? amount)
    {
        if (string.IsNullOrWhiteSpace(title)) return "请填写应付内容";
        if (amount == null) return "请填写金额";
        if (amount < 0) return "金额不能小于 0";
        return null;
    }

    private async Task<int?> GetContractIdAsync(int projectId)
        => await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == projectId)
            .Select(p => (int?)p.ContractId)
            .FirstOrDefaultAsync();

    private async Task<List<SysDictionary>> GetDictionaryAsync(string tableName, string type)
        => await _db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == tableName && d.Type == type)
            .OrderBy(d => d.Sort)
            .ToListAsync();

    private async Task<Dictionary<short, string>> GetDictionaryNamesAsync(string tableName, string type)
        => (await GetDictionaryAsync(tableName, type))
            .ToDictionary(d => d.DictionaryId, d => d.Name);

    private async Task<Dictionary<int, string>> BuildProjectNameMapAsync(IEnumerable<int?> projectIds)
    {
        var ids = projectIds.Where(id => id > 0).Select(id => id!.Value).Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<int, string>();
        return await _db.ProjBaseInfos.AsNoTracking()
            .Where(p => ids.Contains(p.ProjectId))
            .ToDictionaryAsync(p => p.ProjectId, p => p.Name ?? "");
    }

    /// <summary>发票开票状态文案（Fina_Invoice.Status：249 提交 / 250 审核 / 251 完成，取自 DataConfig InvoiceFlowStatus）。</summary>
    private static string InvoiceStatusText(short status) => status switch
    {
        249 => "提交", 250 => "审核", 251 => "完成", _ => status.ToString()
    };

    // ---- 编号发号（移植 FinanceNumberService：类型前缀 + Fin_NumberSequence 原子取号） ----

    private static string FinancePrefix(FinanceRecordKind kind) => kind switch
    {
        FinanceRecordKind.Receiveable => "YS",
        FinanceRecordKind.HasReceived => "SK",
        FinanceRecordKind.Payable => "YF",
        FinanceRecordKind.HasPayable => "FK",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    /// <summary>格式化编号：序号 1 → YS001；超过 999 自然变四位。</summary>
    public static string BuildFinanceNumber(FinanceRecordKind kind, int sequence)
        => FinancePrefix(kind) + sequence.ToString("000");

    /// <summary>原子取下一个编号（MERGE + OUTPUT，立即占用序号）。</summary>
    public async Task<string> NextFinanceNumberAsync(FinanceRecordKind kind)
    {
        var seqType = FinancePrefix(kind);
        var conn = _db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose) await conn.OpenAsync();
        try
        {
            using var cmd = conn.CreateCommand();
            var current = _db.Database.CurrentTransaction;
            if (current != null) cmd.Transaction = current.GetDbTransaction();

            cmd.CommandText = """
                MERGE INTO dbo.Fin_NumberSequence WITH (HOLDLOCK) AS t
                USING (SELECT @SeqType AS SeqType) AS s ON t.SeqType = s.SeqType
                WHEN MATCHED THEN UPDATE SET LastValue = t.LastValue + 1
                WHEN NOT MATCHED THEN INSERT (SeqType, LastValue) VALUES (@SeqType, 1)
                OUTPUT inserted.LastValue;
                """;
            var p = cmd.CreateParameter();
            p.ParameterName = "@SeqType";
            p.DbType = DbType.String;
            p.Value = seqType;
            cmd.Parameters.Add(p);

            var value = await cmd.ExecuteScalarAsync();
            if (value is null or DBNull)
                throw new InvalidOperationException($"财务编号发号失败：{seqType}");
            return BuildFinanceNumber(kind, Convert.ToInt32(value));
        }
        finally
        {
            if (shouldClose) await conn.CloseAsync();
        }
    }
}
