using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data.Entities;

namespace QQCPA.Server.Data;

/// <summary>
/// QQCPA.Server 专属 DbContext：只映射四个模块用到的 21 张既有表。
/// DB-first —— 共享库归 WPF 所有，本应用不做迁移，列名/长度与 QQCPA/Models 保持一致。
/// </summary>
public class SageLightDbContext : DbContext
{
    public SageLightDbContext(DbContextOptions<SageLightDbContext> options) : base(options)
    {
    }

    public DbSet<CustOrganization> CustOrganizations => Set<CustOrganization>();
    public DbSet<CustConnectionPerson> CustConnectionPeople => Set<CustConnectionPerson>();
    public DbSet<CustChannel> CustChannels => Set<CustChannel>();
    public DbSet<ProjBaseInfo> ProjBaseInfos => Set<ProjBaseInfo>();
    public DbSet<ProjReportInfo> ProjReportInfos => Set<ProjReportInfo>();
    public DbSet<ProjSignReport> ProjSignReports => Set<ProjSignReport>();
    public DbSet<ContractBaseInfo> ContractBaseInfos => Set<ContractBaseInfo>();
    public DbSet<SysUser> SysUsers => Set<SysUser>();
    public DbSet<SysUserRole> SysUserRoles => Set<SysUserRole>();
    public DbSet<SysRole> SysRoles => Set<SysRole>();
    public DbSet<SysRoleModule> SysRoleModules => Set<SysRoleModule>();
    public DbSet<SysDictionary> SysDictionaries => Set<SysDictionary>();
    public DbSet<SysFileDictionary> SysFileDictionaries => Set<SysFileDictionary>();
    public DbSet<SysProjectDictionary> SysProjectDictionaries => Set<SysProjectDictionary>();
    public DbSet<SysInstitution> SysInstitutions => Set<SysInstitution>();
    public DbSet<SysOrganization> SysOrganizations => Set<SysOrganization>();
    public DbSet<SysReferenceNumber> SysReferenceNumbers => Set<SysReferenceNumber>();
    public DbSet<SysUserDingTalk> SysUserDingTalks => Set<SysUserDingTalk>();
    public DbSet<SysUserLog> SysUserLogs => Set<SysUserLog>();
    public DbSet<FlowDealTransation> FlowDealTransations => Set<FlowDealTransation>();
    public DbSet<FlowNode> FlowNodes => Set<FlowNode>();
    // UC012/UC013（项目详情财务页签、报告页签、流程进度、群聊）补映射：全部既有表，DB-first 只读映射 + 业务写入。
    public DbSet<FlowBaseInfo> FlowBaseInfos => Set<FlowBaseInfo>();
    public DbSet<FlowFormType> FlowFormTypes => Set<FlowFormType>();
    public DbSet<FlowOpinion> FlowOpinions => Set<FlowOpinion>();
    public DbSet<ContractReceiveable> ContractReceiveables => Set<ContractReceiveable>();
    public DbSet<ContractPayable> ContractPayables => Set<ContractPayable>();
    public DbSet<FinaHasReceived> FinaHasReceiveds => Set<FinaHasReceived>();
    public DbSet<FinaHasPayable> FinaHasPayables => Set<FinaHasPayable>();
    public DbSet<FinaInvoice> FinaInvoices => Set<FinaInvoice>();
    // 财务台账（收款/付款/发票冲销）与编号序列表。
    public DbSet<FinaRealCollection> FinaRealCollections => Set<FinaRealCollection>();
    public DbSet<FinaRealPayable> FinaRealPayables => Set<FinaRealPayable>();
    public DbSet<FinaInvoiceReversal> FinaInvoiceReversals => Set<FinaInvoiceReversal>();
    public DbSet<FinNumberSequence> FinNumberSequences => Set<FinNumberSequence>();
    public DbSet<BankAccount> BankAccounts => Set<BankAccount>();
    public DbSet<ProjChatMessage> ProjChatMessages => Set<ProjChatMessage>();
    public DbSet<ProjGroupMember> ProjGroupMembers => Set<ProjGroupMember>();
    public DbSet<ProjMessageReadStatus> ProjMessageReadStatuses => Set<ProjMessageReadStatus>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // 复合主键：EF Core 不支持在两个属性上同时用 [Key]，必须 Fluent 配置。
        modelBuilder.Entity<SysUserRole>().HasKey(x => new { x.UserId, x.RoleId });
        modelBuilder.Entity<SysRoleModule>().HasKey(x => new { x.RoleId, x.ModuleId });

        // 老库这些表带数据库触发器：EF 默认用 OUTPUT 取回自增值，会被触发器拒绝。
        modelBuilder.Entity<ProjBaseInfo>().ToTable(t => t.UseSqlOutputClause(false));
        modelBuilder.Entity<ContractBaseInfo>().ToTable(t => t.UseSqlOutputClause(false));
        modelBuilder.Entity<ProjReportInfo>().ToTable(t => t.UseSqlOutputClause(false));
        // 实收/实付主表带 AFTER INSERT 触发器（按 RelationID 回填明细外键），同样必须关掉 OUTPUT。
        modelBuilder.Entity<FinaRealCollection>().ToTable(t => t.UseSqlOutputClause(false));
        modelBuilder.Entity<FinaRealPayable>().ToTable(t => t.UseSqlOutputClause(false));

        // 无导航的弱关联：显式声明外键关系，避免 EF 把 CSV 字符串误当外键。
        modelBuilder.Entity<ProjReportInfo>()
            .HasOne(r => r.Project)
            .WithMany(p => p.ProjReportInfos)
            .HasForeignKey(r => r.ProjectId);

        modelBuilder.Entity<ProjSignReport>()
            .HasOne(s => s.Report)
            .WithMany(r => r.ProjSignReports)
            .HasForeignKey(s => s.ReportId);

        modelBuilder.Entity<CustConnectionPerson>()
            .HasOne(c => c.Cust)
            .WithMany(o => o.CustConnectionPeople)
            .HasForeignKey(c => c.CustId);

        modelBuilder.Entity<CustOrganization>()
            .HasOne(o => o.ChannelNavigation)
            .WithMany()
            .HasForeignKey(o => o.Channel);
    }
}
