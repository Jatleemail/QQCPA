using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC004_CustomerDelete;

public enum DeleteCustomerStatus
{
    Ok,
    Forbidden,
    NotFound,
    Referenced,
}

/// <summary>
/// UC-004 客户删除：被任何项目或合同的客户清单引用时拒绝；否则同事务删除联系人与客户。
/// CSV 按逗号拆分后精确比较，避免 "12" 命中 "123"。
/// </summary>
public sealed class CustomerDeleteService
{
    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public CustomerDeleteService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<DeleteCustomerStatus> DeleteAsync(
        int custId, PermissionService permissions, int userId)
    {
        if (!permissions.CanDelete("002001"))
            return DeleteCustomerStatus.Forbidden;

        var customer = await _db.CustOrganizations
            .Include(c => c.CustConnectionPeople)
            .FirstOrDefaultAsync(c => c.CustId == custId);

        if (customer is null) return DeleteCustomerStatus.NotFound;

        var referenced = await IsReferencedAsync(custId);
        if (referenced) return DeleteCustomerStatus.Referenced;

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await _db.Database.BeginTransactionAsync()
            : null;

        try
        {
            _db.CustConnectionPeople.RemoveRange(customer.CustConnectionPeople);
            _db.CustOrganizations.Remove(customer);
            await _db.SaveChangesAsync();

            if (ownsTransaction)
                await transaction!.CommitAsync();

            await _audit.WriteAsync(userId, "客户信息", "删除", $"客户 {customer.Name}");
            return DeleteCustomerStatus.Ok;
        }
        catch
        {
            if (ownsTransaction)
                await transaction!.RollbackAsync();
            throw;
        }
    }

    private async Task<bool> IsReferencedAsync(int custId)
    {
        // 在库里按 CSV 成员精确匹配，避免把 2 万项目的客户串拉进内存。
        var result = await _db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN
                EXISTS (
                    SELECT 1 FROM Proj_BaseInfo p
                    WHERE EXISTS (
                        SELECT 1 FROM STRING_SPLIT(ISNULL(p.CustomerIDs, ''), ',') s
                        WHERE TRY_CAST(s.value AS int) = {custId}))
                OR EXISTS (
                    SELECT 1 FROM Contract_BaseInfo c
                    WHERE EXISTS (
                        SELECT 1 FROM STRING_SPLIT(ISNULL(c.Customers, ''), ',') s
                        WHERE TRY_CAST(s.value AS int) = {custId}))
            THEN 1 ELSE 0 END AS Value
            """).SingleAsync();

        return result == 1;
    }

    public static bool CsvContains(string? csv, int id)
    {
        if (string.IsNullOrWhiteSpace(csv)) return false;

        foreach (var part in csv.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part.Trim(), out var value) && value == id)
                return true;
        }

        return false;
    }
}
