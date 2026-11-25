using QQCPA.Server.Services;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Features.UC003_CustomerEdit;

public sealed class ContactEditModel
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Sex { get; set; }
    public string? Department { get; set; }
    public string? Post { get; set; }
    public string? Cellphone { get; set; }
    public string? OfficePhone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    public string? Des { get; set; }
}

public sealed class CustomerEditModel
{
    public int CustId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int? CustomerType { get; set; }
    public int? CustomerCategory { get; set; }
    public int? Channel { get; set; }
    public string? Sales { get; set; }
    public int? OrganizationType { get; set; }
    public int? Trade { get; set; }
    public string? Address { get; set; }
    public string? Zipcode { get; set; }
    public string? Description { get; set; }
    public DateTime? CreateTime { get; set; }
    public List<ContactEditModel> Contacts { get; set; } = new();
}

public sealed record CustomerLookups(
    IReadOnlyList<LookupItem> CustomerTypes,
    IReadOnlyList<LookupItem> CustomerCategories,
    IReadOnlyList<LookupItem> OrganizationTypes,
    IReadOnlyList<LookupItem> Industries,
    IReadOnlyList<LookupItem> Channels,
    IReadOnlyList<LookupItem> Users);

public enum SaveCustomerStatus
{
    Ok,
    NameRequired,
    ContactNameRequired,
    NameTooLong,
    ContactNameTooLong,
    DuplicateName,
    Forbidden,
    CustomerNotFound,
}

public sealed record SaveCustomerResult(SaveCustomerStatus Status, int CustId = 0);

/// <summary>
/// UC-003 客户新建/编辑（含联系人）：名称查重、状态默认活动（44）、客户与联系人同事务。
/// 联系人按 Id 同步（新增/更新/删除），删除为物理删除。
/// </summary>
public sealed class CustomerEditService
{
    private const short ActiveStatus = 44;

    private readonly SageLightDbContext _db;
    private readonly AuditLogService _audit;

    public CustomerEditService(SageLightDbContext db, AuditLogService audit)
    {
        _db = db;
        _audit = audit;
    }

    public async Task<CustomerLookups> GetLookupsAsync()
    {
        var types = new[] { "CustomerType", "CustomerCategory", "OrganizationalType", "Industry" };
        var dictionaries = await _db.SysDictionaries.AsNoTracking()
            .Where(d => types.Contains(d.Type))
            .OrderBy(d => d.Sort).ThenBy(d => d.Name)
            .ToListAsync();

        IReadOnlyList<LookupItem> For(string type) => dictionaries
            .Where(d => d.Type == type)
            .Select(d => new LookupItem(d.DictionaryId, d.Name))
            .ToList();

        var channels = await _db.CustChannels.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new LookupItem(c.ChannelId, c.Name))
            .ToListAsync();

        var users = await _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != 29)
            .OrderBy(u => u.Name)
            .Select(u => new LookupItem(u.UserId, u.Name))
            .ToListAsync();

        return new CustomerLookups(
            For("CustomerType"), For("CustomerCategory"), For("OrganizationalType"),
            For("Industry"), channels, users);
    }

    public async Task<CustomerEditModel?> LoadAsync(int custId)
    {
        var entity = await _db.CustOrganizations.AsNoTracking()
            .Include(c => c.CustConnectionPeople)
            .FirstOrDefaultAsync(c => c.CustId == custId);
        if (entity is null) return null;

        return new CustomerEditModel
        {
            CustId = entity.CustId,
            Name = entity.Name ?? string.Empty,
            CustomerType = entity.CustomerType,
            CustomerCategory = entity.CustomerCategory,
            Channel = entity.Channel,
            Sales = entity.Sales,
            OrganizationType = entity.OrganizationType,
            Trade = entity.Trade,
            Address = entity.Address,
            Zipcode = entity.Zipcode,
            Description = entity.Description,
            CreateTime = entity.CreateTime,
            Contacts = entity.CustConnectionPeople
                .OrderBy(p => p.Id)
                .Select(p => new ContactEditModel
                {
                    Id = p.Id,
                    Name = p.Name ?? string.Empty,
                    Sex = p.Sex,
                    Department = p.Department,
                    Post = p.Post,
                    Cellphone = p.Cellphone,
                    OfficePhone = p.OfficePhone,
                    Email = p.Email,
                    Address = p.Address,
                    Des = p.Des,
                })
                .ToList(),
        };
    }

    public async Task<SaveCustomerResult> SaveAsync(
        CustomerEditModel model, PermissionService permissions, int userId)
    {
        var isNew = model.CustId == 0;
        var allowed = isNew
            ? permissions.CanCreate("002001")
            : permissions.CanModify("002001");
        if (!allowed) return new SaveCustomerResult(SaveCustomerStatus.Forbidden);

        var name = (model.Name ?? string.Empty).Trim();
        if (name.Length == 0) return new SaveCustomerResult(SaveCustomerStatus.NameRequired);
        if (name.Length > 100) return new SaveCustomerResult(SaveCustomerStatus.NameTooLong);

        if (model.Contacts.Any(c => string.IsNullOrWhiteSpace(c.Name)))
            return new SaveCustomerResult(SaveCustomerStatus.ContactNameRequired);

        if (model.Contacts.Any(c => (c.Name ?? string.Empty).Trim().Length > 20))
            return new SaveCustomerResult(SaveCustomerStatus.ContactNameTooLong);

        var duplicate = await _db.CustOrganizations.AsNoTracking()
            .AnyAsync(c => c.Name == name && c.CustId != model.CustId);
        if (duplicate) return new SaveCustomerResult(SaveCustomerStatus.DuplicateName);

        var ownsTransaction = _db.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await _db.Database.BeginTransactionAsync()
            : null;

        try
        {
            var now = DateTime.Now;
            CustOrganization entity;

            if (isNew)
            {
                entity = new CustOrganization
                {
                    Name = name,
                    Status = ActiveStatus,
                    CreateTime = now,
                    CreateUserId = userId,
                };
                _db.CustOrganizations.Add(entity);
            }
            else
            {
                var existing = await _db.CustOrganizations
                    .Include(c => c.CustConnectionPeople)
                    .FirstOrDefaultAsync(c => c.CustId == model.CustId);
                if (existing is null) return new SaveCustomerResult(SaveCustomerStatus.CustomerNotFound);
                entity = existing;
                entity.Name = name;
            }

            entity.CustomerType = (short?)model.CustomerType;
            entity.CustomerCategory = (short?)model.CustomerCategory;
            entity.Channel = model.Channel;
            entity.Sales = model.Sales;
            entity.OrganizationType = (short?)model.OrganizationType;
            entity.Trade = (short?)model.Trade;
            entity.Address = model.Address;
            entity.Zipcode = model.Zipcode;
            entity.Description = model.Description;

            SyncContacts(entity, model.Contacts, now, userId);

            await _db.SaveChangesAsync();

            if (ownsTransaction)
                await transaction!.CommitAsync();

            // 电路级 DbContext 长期存活：保存后清空跟踪，避免下次操作读到陈旧实体。
            _db.ChangeTracker.Clear();

            await _audit.WriteAsync(userId, "客户信息", isNew ? "新建" : "修改",
                $"客户 {name}");

            return new SaveCustomerResult(SaveCustomerStatus.Ok, entity.CustId);
        }
        catch
        {
            if (ownsTransaction)
                await transaction!.RollbackAsync();
            throw;
        }
    }

    private void SyncContacts(
        CustOrganization entity, IReadOnlyList<ContactEditModel> contacts, DateTime now, int userId)
    {
        var incoming = contacts.Where(c => c.Id != 0)
            .ToDictionary(c => c.Id);

        var removed = entity.CustConnectionPeople
            .Where(existing => !incoming.ContainsKey(existing.Id))
            .ToList();

        foreach (var contact in removed)
            _db.CustConnectionPeople.Remove(contact);

        foreach (var model in contacts)
        {
            if (model.Id == 0)
            {
                entity.CustConnectionPeople.Add(new CustConnectionPerson
                {
                    Name = model.Name.Trim(),
                    Sex = model.Sex,
                    Department = model.Department,
                    Post = model.Post,
                    Cellphone = model.Cellphone,
                    OfficePhone = model.OfficePhone,
                    Email = model.Email,
                    Address = model.Address,
                    Des = model.Des,
                    CreateTime = now,
                    CreateUserId = userId,
                });
                continue;
            }

            var existing = entity.CustConnectionPeople.FirstOrDefault(c => c.Id == model.Id);
            if (existing is null)
            {
                // 提交了不存在/已删除的联系人 Id：按新增处理，而不是 500。
                entity.CustConnectionPeople.Add(new CustConnectionPerson
                {
                    Name = model.Name.Trim(),
                    Sex = model.Sex,
                    Department = model.Department,
                    Post = model.Post,
                    Cellphone = model.Cellphone,
                    OfficePhone = model.OfficePhone,
                    Email = model.Email,
                    Address = model.Address,
                    Des = model.Des,
                    CreateTime = now,
                    CreateUserId = userId,
                });
                continue;
            }

            existing.Name = model.Name.Trim();
            existing.Sex = model.Sex;
            existing.Department = model.Department;
            existing.Post = model.Post;
            existing.Cellphone = model.Cellphone;
            existing.OfficePhone = model.OfficePhone;
            existing.Email = model.Email;
            existing.Address = model.Address;
            existing.Des = model.Des;
        }
    }
}
