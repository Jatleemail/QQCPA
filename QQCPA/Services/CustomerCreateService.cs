using System.Collections.Generic;
using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>客户新增结果。</summary>
public sealed record CustomerCreateResult(bool Success, int CustId, string Error);

/// <summary>
/// 客户新增向导落库服务：重名校验 + 客户/联系人单次 SaveChanges 原子落库。
/// 由 CustomerWindow 向导「确认创建」步骤调用；后端直测（CustomerCreateServiceTests）
/// 覆盖同一契约。
/// </summary>
public static class CustomerCreateService
{
    /// <summary>
    /// 名称查重：与 CustomerWindow.SaveBaseInfo 相同语义（等值比较，
    /// 库排序规则 Chinese_PRC_CI_AS：大小写不敏感、忽略尾随空格；含已删除客户）。
    /// </summary>
    public static bool IsDuplicateName(SageLightDbContext db, string name, int excludeCustId = 0)
        => db.CustOrganizations.Any(c => c.Name == name && c.CustId != excludeCustId);

    /// <summary>
    /// 新建客户默认状态：优先取 DataConfig.xml 的 CustomerStatus/Activity；
    /// 配置缺失时回退到字典中表名为 Cust_Organization、名称为「活动」的状态。
    /// </summary>
    public static short? ResolveActiveStatusId(SageLightDbContext db)
    {
        if (DataConfigModel.Instance.CustomerStatus.TryGetValue("Activity", out var id))
            return id;

        return ResolveActiveStatusIdFromDictionary(db);
    }

    /// <summary>
    /// DataConfig 缺失时使用的字典回退：Cust_Organization 表中名称为「活动」的 Status 字典项。
    /// 单独公开以便后端直测覆盖这条 SQL 谓词（DataConfig 存在时上层不会走到它）。
    /// </summary>
    public static short? ResolveActiveStatusIdFromDictionary(SageLightDbContext db)
        => db.SysDictionaries.AsNoTracking()
            .Where(d => d.TableName == "Cust_Organization"
                        && d.Type == DictType.Status
                        && d.Name == "活动")
            .Select(d => (short?)d.DictionaryId)
            .FirstOrDefault();

    /// <summary>
    /// 新建客户：校验名称非空、不与既有客户重名，然后客户 + 全部联系人在
    /// <b>一次</b> SaveChanges 中落库（失败整体回滚，不残留部分数据）。
    /// 联系人 CustId 由本方法回填为新生成的客户 ID。
    /// CreateTime/CreateUserId 由调用方设置。
    /// </summary>
    public static CustomerCreateResult Create(
        SageLightDbContext db, CustOrganization customer, IList<CustConnectionPerson> contacts)
    {
        var name = customer.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name))
            return new CustomerCreateResult(false, 0, "名称不能为空");

        customer.Name = name;
        if (IsDuplicateName(db, name))
            return new CustomerCreateResult(false, 0, "客户名称已存在");

        // 新建客户一律置为「活动」状态（界面已隐藏状态字段）。
        var activeStatusId = ResolveActiveStatusId(db);
        if (activeStatusId.HasValue)
            customer.Status = activeStatusId.Value;

        try
        {
            // 经导航属性关联：EF 按依赖顺序插入并在 SaveChanges 后回填联系人 CustId
            foreach (var cp in contacts)
                customer.CustConnectionPeople.Add(cp);
            db.CustOrganizations.Add(customer);
            db.SaveChanges();
            return new CustomerCreateResult(true, customer.CustId, "");
        }
        catch (Exception ex)
        {
            // SaveChanges 失败不会回滚变更跟踪器：客户/联系人仍是 Added 状态留在
            // 调用方上下文里，下次 SaveChanges（无论本服务重试还是窗口其他保存）
            // 会把幽灵数据一并落库。此处显式 Detach，保证失败后上下文干净。
            db.Entry(customer).State = Microsoft.EntityFrameworkCore.EntityState.Detached;
            foreach (var cp in contacts)
                db.Entry(cp).State = Microsoft.EntityFrameworkCore.EntityState.Detached;

            var msg = ex.InnerException?.Message ?? ex.Message;
            return new CustomerCreateResult(false, 0, msg);
        }
    }
}
