using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Models;
using QQCPA.Services;

namespace QQCPA.Data;

public partial class SageLightDbContext : DbContext
{
    public SageLightDbContext()
    {
    }

    public SageLightDbContext(DbContextOptions<SageLightDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<BankAccount> BankAccounts { get; set; }

    public virtual DbSet<ContractBaseInfo> ContractBaseInfos { get; set; }

    public virtual DbSet<ContractNumberRule> ContractNumberRules { get; set; }

    public virtual DbSet<ContractPayable> ContractPayables { get; set; }

    public virtual DbSet<ContractReceiveable> ContractReceiveables { get; set; }

    public virtual DbSet<CustChannel> CustChannels { get; set; }

    public virtual DbSet<CustConnectionPerson> CustConnectionPeople { get; set; }

    public virtual DbSet<CustOrganization> CustOrganizations { get; set; }

    public virtual DbSet<FileManagement> FileManagements { get; set; }

    public virtual DbSet<FinaContractAccountReceiveable> FinaContractAccountReceiveables { get; set; }

    public virtual DbSet<FinaHasPayable> FinaHasPayables { get; set; }

    public virtual DbSet<FinaHasReceived> FinaHasReceiveds { get; set; }

    public virtual DbSet<FinaInvoice> FinaInvoices { get; set; }

    public virtual DbSet<FinaInvoiceDetail> FinaInvoiceDetails { get; set; }

    public virtual DbSet<FinaInvoiceReversal> FinaInvoiceReversals { get; set; }

    public virtual DbSet<FinaRealCollection> FinaRealCollections { get; set; }

    public virtual DbSet<FinaRealPayable> FinaRealPayables { get; set; }

    public virtual DbSet<FinNumberSequence> FinNumberSequences { get; set; }

    public virtual DbSet<FlowBaseInfo> FlowBaseInfos { get; set; }

    public virtual DbSet<FlowDealTransation> FlowDealTransations { get; set; }

    public virtual DbSet<FlowFormType> FlowFormTypes { get; set; }

    public virtual DbSet<FlowNode> FlowNodes { get; set; }

    public virtual DbSet<FlowOpinion> FlowOpinions { get; set; }

    public virtual DbSet<MessageReadStatus> MessageReadStatuses { get; set; }

    public virtual DbSet<PersDailyReport> PersDailyReports { get; set; }

    public virtual DbSet<PersEmployInfo> PersEmployInfos { get; set; }

    public virtual DbSet<PersFileDictionary> PersFileDictionaries { get; set; }

    public virtual DbSet<PersPositionChange> PersPositionChanges { get; set; }

    public virtual DbSet<ProjBaseInfo> ProjBaseInfos { get; set; }

    public virtual DbSet<ProjChatMessage> ProjChatMessages { get; set; }

    public virtual DbSet<ProjGroupMember> ProjGroupMembers { get; set; }

    public virtual DbSet<ProjMessageReadStatus> ProjMessageReadStatuses { get; set; }

    public virtual DbSet<ProjUploadTask> ProjUploadTasks { get; set; }

    public virtual DbSet<ProjModifyReportLog> ProjModifyReportLogs { get; set; }

    public virtual DbSet<ProjNumberRule> ProjNumberRules { get; set; }

    public virtual DbSet<ProjReportInfo> ProjReportInfos { get; set; }

    public virtual DbSet<ProjSignReport> ProjSignReports { get; set; }

    public virtual DbSet<ProjTaskInfo> ProjTaskInfos { get; set; }

    public virtual DbSet<ProjTaskRecord> ProjTaskRecords { get; set; }

    public virtual DbSet<ProjTaskType> ProjTaskTypes { get; set; }

    public virtual DbSet<ProjWorkPlan> ProjWorkPlans { get; set; }

    public virtual DbSet<SysDictionary> SysDictionaries { get; set; }

    public virtual DbSet<SysFileDictionary> SysFileDictionaries { get; set; }

    public virtual DbSet<SysInformation> SysInformations { get; set; }

    public virtual DbSet<SysInformationDetail> SysInformationDetails { get; set; }

    public virtual DbSet<SysInstitution> SysInstitutions { get; set; }

    public virtual DbSet<SysMessage> SysMessages { get; set; }

    public virtual DbSet<SysMessageBoard> SysMessageBoards { get; set; }

    public virtual DbSet<SysModule> SysModules { get; set; }

    public virtual DbSet<SysOrganization> SysOrganizations { get; set; }

    public virtual DbSet<SysPerformanceBatchLog> SysPerformanceBatchLogs { get; set; }

    public virtual DbSet<SysPerformanceBatchLogDetail> SysPerformanceBatchLogDetails { get; set; }

    public virtual DbSet<SysRealCollectionImportBatch> SysRealCollectionImportBatches { get; set; }

    public virtual DbSet<SysRealCollectionImportBatchDetail> SysRealCollectionImportBatchDetails { get; set; }

    public virtual DbSet<SysRealPayableImportBatch> SysRealPayableImportBatches { get; set; }

    public virtual DbSet<SysRealPayableImportBatchDetail> SysRealPayableImportBatchDetails { get; set; }

    public virtual DbSet<SysPosition> SysPositions { get; set; }

    public virtual DbSet<SysProjectDictionary> SysProjectDictionaries { get; set; }

    public virtual DbSet<SysReferenceNumber> SysReferenceNumbers { get; set; }

    public virtual DbSet<SysRole> SysRoles { get; set; }

    public virtual DbSet<SysRoleModule> SysRoleModules { get; set; }

    public virtual DbSet<SysUsbtoken> SysUsbtokens { get; set; }

    public virtual DbSet<SysUser> SysUsers { get; set; }

    public virtual DbSet<SysUserDingTalk> SysUserDingTalks { get; set; }

    public virtual DbSet<SysUserLog> SysUserLogs { get; set; }

    public virtual DbSet<SysUserRole> SysUserRoles { get; set; }

    public virtual DbSet<TempPay> TempPays { get; set; }

    public virtual DbSet<CustomerListRow> CustomerListRows { get; set; }

    public virtual DbSet<SalesChannelListRow> SalesChannelListRows { get; set; }

    public virtual DbSet<ContractListRow> ContractListRows { get; set; }

    public virtual DbSet<ProjReportListRow> ProjectReportListRows { get; set; }

    public virtual DbSet<ContractFinanceListRow> ContractFinanceListRows { get; set; }

    public virtual DbSet<ProFinanceSummaryRow> ProFinanceSummaryRows { get; set; }

    public virtual DbSet<InvoiceListRow> InvoiceListRows { get; set; }

    public virtual DbSet<InvoiceReversalListRow> InvoiceReversalListRows { get; set; }

    public virtual DbSet<RealCollectionListRow> RealCollectionListRows { get; set; }

    public virtual DbSet<RealPayableListRow> RealPayableListRows { get; set; }

    public virtual DbSet<ViewProjectInfo> ViewProjectInfos { get; set; }

    public virtual DbSet<ViewProjectSettleAmount> ViewProjectSettleAmounts { get; set; }

    public virtual DbSet<ViewTest> ViewTests { get; set; }

    // ---------------------------------------------------------------------
    // 用户日志（操作审计）保存拦截。
    // BuildLogs 必须在 base.SaveChanges 之前取快照（保存后状态变为 Unchanged）；
    // 日志用 base.SaveChanges 写入，绝不能调用 this.SaveChanges（会递归）。
    // SysUserLog 在排除名单中，日志写入本身不会再产生日志。
    //
    // 限制（R16）：acceptAllChangesOnSuccess == false 时跳过审计写入。该模式下业务实体
    // 保存后仍处于 Added/Modified，若随后保存日志（base.SaveChanges）会重复提交业务实体，
    // 造成重复插入或标识键冲突。宁可不写这一条审计，也绝不让审计破坏业务保存。
    // ---------------------------------------------------------------------

    /// <summary>
    /// 保存并写入操作审计：先取变更快照，业务保存成功后再提交日志。
    /// 限制：<paramref name="acceptAllChangesOnSuccess"/> 为 <c>false</c> 时不写审计，
    /// 因为业务实体仍处于 Added/Modified，继续保存日志会重复提交它们。
    /// </summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var logs = acceptAllChangesOnSuccess ? UserAuditLogService.BuildLogs(this) : null;
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        if (logs != null)
            UserAuditLogService.WriteLogs(this, logs, () => base.SaveChanges(true));
        return result;
    }

    /// <summary>保存并写入操作审计（等价于 <see cref="SaveChanges(bool)"/> 传 <c>true</c>）。</summary>
    public override int SaveChanges() => SaveChanges(true);

    /// <summary>
    /// 异步保存并写入操作审计。限制同 <see cref="SaveChanges(bool)"/>：
    /// <paramref name="acceptAllChangesOnSuccess"/> 为 <c>false</c> 时不写审计。
    /// </summary>
    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var logs = acceptAllChangesOnSuccess ? UserAuditLogService.BuildLogs(this) : null;
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        if (logs != null)
            UserAuditLogService.WriteLogs(this, logs, () => base.SaveChanges(true));
        return result;
    }

    /// <summary>异步保存并写入操作审计（等价于传 <c>true</c>）。</summary>
    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => SaveChangesAsync(true, cancellationToken);

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            // 优先 App.config；缺失时回退环境变量 SAGELIGHTDB_CONNECTION
            // （便于测试宿主 / 容器等 ConfigurationManager 不可用的场景注入连接串）
            var connStr = System.Configuration.ConfigurationManager
                .ConnectionStrings["SageLightDb"]?.ConnectionString;

            if (string.IsNullOrWhiteSpace(connStr))
                connStr = Environment.GetEnvironmentVariable("SAGELIGHTDB_CONNECTION");

            if (string.IsNullOrWhiteSpace(connStr))
            {
                throw new InvalidOperationException(
                    "未找到数据库连接字符串 'SageLightDb'。请在 App.config 的 connectionStrings 节点中配置，或设置环境变量 SAGELIGHTDB_CONNECTION。");
            }

            optionsBuilder.UseSqlServer(connStr, opts => opts.CommandTimeout(120));
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BankAccount>(entity =>
        {
            entity.HasKey(e => e.AccountId).HasName("PK_BankAcountID");

            entity.Property(e => e.AccountName).HasComment("开户人");
            entity.Property(e => e.AccountNumber).HasComment("账户");
            entity.Property(e => e.AccountOpenBank).HasComment("开户行");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUser).HasComment("创建者");
            entity.Property(e => e.InstitutionId).HasComment("机构");
            entity.Property(e => e.Status).HasComment("账户状态");
        });

        modelBuilder.Entity<ContractBaseInfo>(entity =>
        {
            entity.HasKey(e => e.ContractId).HasName("PK_Sys_Contract");

            entity.ToTable("Contract_BaseInfo", tb => tb.HasTrigger("trg_ContractBaseInfo_Update"));

            entity.Property(e => e.ContractId).HasComment("合同ID");
            entity.Property(e => e.ContractNumber).HasComment("完整合同编号（生成后冻结）");
            entity.Property(e => e.IsAutoCreated).HasComment("是否由项目自动创建");
            entity.Property(e => e.Annual).IsFixedLength();
            entity.Property(e => e.BeginDate).HasComment("开始日期");
            entity.Property(e => e.ChannelId).HasComment("销售渠道");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建人");
            entity.Property(e => e.Customers).HasComment("客户");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.EndDate).HasComment("结束日期");
            entity.Property(e => e.InstitutionId).HasComment("机构");
            entity.Property(e => e.Name).HasComment("名称");
            entity.Property(e => e.SalesUserId).HasComment("业务人员");
            entity.Property(e => e.ServiceOrganization).HasComment("服务单位");
            entity.Property(e => e.SignDate).HasComment("签约日期");
            entity.Property(e => e.Status).HasComment("状态");
        });

        modelBuilder.Entity<ContractNumberRule>(entity =>
        {
            entity.Property(e => e.Annual)
                .IsFixedLength()
                .HasComment("年度");
            entity.Property(e => e.DigitCapacity).HasComment("顺序号的位数，默认为4位");
            entity.Property(e => e.Expression).HasComment("表达式，用于设置客户的编号显示样式");
            entity.Property(e => e.InitialNumber).HasComment("初始编号");
            entity.Property(e => e.InstitutionId).HasComment("机构");
            entity.Property(e => e.NumberRoleId)
                .ValueGeneratedOnAdd()
                .HasComment("编号");
            entity.Property(e => e.ReserveNumber).HasComment("保留编号");
            entity.Property(e => e.SequenceNumber).HasComment("顺序号");
            entity.Property(e => e.Sort).HasComment("排序号");
        });

        modelBuilder.Entity<ContractPayable>(entity =>
        {
            entity.HasKey(e => e.PayableId).HasName("PK_Fina_Payable");

            entity.ToTable("Contract_Payable", tb => tb.HasComment("应付款数据表"));

            entity.Property(e => e.PayableId).HasComment("应付(编号)");
            entity.Property(e => e.AccountPayableType).HasComment("付款类型（渠道费、回扣）");
            entity.Property(e => e.AccountPayableWay).HasComment("付款方式（银行转账、现金、结算）");
            entity.Property(e => e.Amount).HasComment("金额");
            entity.Property(e => e.ContractId).HasComment("合同（编号）");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.InstitutionId).HasComment("付款机构");
            entity.Property(e => e.ProjectId).HasComment("项目（编号）");
            entity.Property(e => e.Title).HasComment("应付款项");

            entity.HasOne(d => d.Contract).WithMany(p => p.ContractPayables).HasConstraintName("FK_Contract_Payable_Contract_BaseInfo");
        });

        modelBuilder.Entity<ContractReceiveable>(entity =>
        {
            entity.HasKey(e => e.ReceiveableId).HasName("PK_Cust_ContractDetailInfo");

            entity.ToTable("Contract_Receiveable", tb => tb.HasComment("合同应收款表"));

            entity.Property(e => e.ReceiveableId).HasComment("应收款编号");
            entity.Property(e => e.Amount).HasComment("金额");
            entity.Property(e => e.ContractId).HasComment("合同（编号）");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.InstitutionId).HasComment("收款机构（编号）");
            entity.Property(e => e.ProjectId).HasComment("项目（编号）");
            entity.Property(e => e.ReceiveableType).HasComment("收款类型（合同金额，垫付金额）");
            entity.Property(e => e.Title).HasComment("应收款项");

            entity.HasOne(d => d.Contract).WithMany(p => p.ContractReceiveables)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Cust_ContractDetailInfo_Cust_ContractBaseInfo");
        });

        modelBuilder.Entity<CustChannel>(entity =>
        {
            entity.Property(e => e.ChannelId).HasComment("自增渠道ID");
            entity.Property(e => e.CreateTime).HasComment("记录创建时间");
            entity.Property(e => e.Des).HasComment("描述");
            entity.Property(e => e.FoundTime).HasComment("渠道创建时间");
            entity.Property(e => e.Name).HasComment("名称");
            entity.Property(e => e.OrganizationType).HasComment("组织形式，机构，个人");
            entity.Property(e => e.Sales).HasComment("开发人员，用户的名字逗号分隔，与salesid对于，");
            entity.Property(e => e.Source).HasComment("来源，比如，直接，开发，中介");
        });

        modelBuilder.Entity<CustConnectionPerson>(entity =>
        {
            entity.Property(e => e.Sex).IsFixedLength();

            entity.HasOne(d => d.Cust).WithMany(p => p.CustConnectionPeople)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Cust_ConnectionPerson_Cust_Organization");
        });

        modelBuilder.Entity<CustOrganization>(entity =>
        {
            entity.Property(e => e.CustId).HasComment("自增客户ID ");
            entity.Property(e => e.Address).HasComment("地址");
            entity.Property(e => e.BusinessDescription).HasComment("经营内容");
            entity.Property(e => e.Channel).HasComment("销售渠道");
            entity.Property(e => e.CustomerType).HasComment("客户单位i，或者是服务单位");
            entity.Property(e => e.Name).HasComment("名称");
            entity.Property(e => e.OrganizationType).HasComment("组织形式");
            entity.Property(e => e.Sales).HasComment("开发人员ID");
            entity.Property(e => e.Status).HasComment("状态");
            entity.Property(e => e.Trade).HasComment("所属行业");
            entity.Property(e => e.Zipcode).HasComment("邮编");

            entity.HasOne(d => d.ChannelNavigation).WithMany(p => p.CustOrganizations).HasConstraintName("FK_Cust_Organization_Cust_Channel");
        });

        modelBuilder.Entity<FileManagement>(entity =>
        {
            entity.HasKey(e => e.FileId).HasName("PK_Doc_Management");
        });

        modelBuilder.Entity<FinaContractAccountReceiveable>(entity =>
        {
            entity.ToTable("Fina_ContractAccountReceiveable", tb => tb.HasComment("财务信息-合同应收表"));

            entity.Property(e => e.ReceiveableId).HasComment("应收编号");
            entity.Property(e => e.Amount).HasComment("合同收款金额");
            entity.Property(e => e.ContractId).HasComment("合同编号");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("记录创建时间");
            entity.Property(e => e.CreateUserId).HasComment("记录创建用户");
            entity.Property(e => e.Description).HasComment("描述");
        });

        modelBuilder.Entity<FinaHasPayable>(entity =>
        {
            entity.HasKey(e => e.HasPayableId).HasName("PK_Fina_HasPayable_1");

            entity.ToTable("Fina_HasPayable", tb => tb.HasComment("已付款数据表"));

            entity.Property(e => e.HasPayableId).HasComment("已付（编号）");
            entity.Property(e => e.Amount)
                .HasDefaultValue(0m)
                .HasComment("金额");
            entity.Property(e => e.BalanceAmount).HasDefaultValue(0m);
            entity.Property(e => e.ContractId).HasComment("合同（编号）");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户编号");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.HasPayableDate).HasComment("付款日期");
            entity.Property(e => e.HasPayableTarget).HasComment("支付对象（如果是渠道，则选择渠道编号；如果是客户，则选择客户编号；如果系统用户，则选择用户编号；如果是其他，则填写文本）");
            entity.Property(e => e.HasPayableTargetType).HasComment("对象类型（渠道，用户、其他）");
            entity.Property(e => e.HasPayableType).HasComment("付款类型（公关费用、渠道费用、业务提成、项目绩效、其他费用）");
            entity.Property(e => e.ProjectId).HasComment("项目( 编号) ");
            entity.Property(e => e.RealPayableId).HasComment("实付（编号）");
            entity.Property(e => e.Title).HasComment("已付款项");

            entity.HasOne(d => d.RealPayable).WithMany(p => p.FinaHasPayables).HasConstraintName("FK_Fina_HasPayable_Fina_RealPayable");
        });

        modelBuilder.Entity<FinaHasReceived>(entity =>
        {
            entity.ToTable("Fina_HasReceived", tb => tb.HasComment("已收记录表"));

            entity.Property(e => e.HasReceivedId).HasComment("已收（编号）");
            entity.Property(e => e.Amount)
                .HasDefaultValue(0m)
                .HasComment("金额");
            entity.Property(e => e.BalanceAmount).HasDefaultValue(0m);
            entity.Property(e => e.ContractId).HasComment("合同（编号）");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户（编号）");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.PaymentsReceivedDate).HasComment("收款日期");
            entity.Property(e => e.ProjectId).HasComment("项目（编号）");
            entity.Property(e => e.RealCollectionId).HasComment("实收款项（编号）");
            entity.Property(e => e.Title).HasComment("已收款项");

            entity.HasOne(d => d.RealCollection).WithMany(p => p.FinaHasReceiveds).HasConstraintName("FK_Fina_HasReceived_Fina_RealCollection");
        });

        modelBuilder.Entity<FinaInvoice>(entity =>
        {
            entity.ToTable("Fina_Invoice", tb => tb.HasComment("发票数据表"));

            entity.Property(e => e.InvoiceId).HasComment("发票（编号）");
            entity.Property(e => e.Amount).HasComment("金额");
            entity.Property(e => e.ContractId).HasComment("发票关联的合同编号");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.CustomerId).HasComment("付款单位（客户编号）");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.InstitutionId).HasComment("收款机构");
            entity.Property(e => e.InvoiceCode).HasComment("发票代码");
            entity.Property(e => e.InvoiceNumber).HasComment("发票号码");
            entity.Property(e => e.InvoicingUser).HasComment("开票人");
            entity.Property(e => e.Status).HasComment("开票状态（提交，审核，完成）");
            entity.Property(e => e.Title).HasComment("项目");
            entity.Property(e => e.TransationGuid)
                .HasDefaultValueSql("(newid())")
                // 显式哨兵：null 不再是“未赋值”，需要写入 NULL 的场景（如冲销红字发票）
                // 会真正插入 NULL；其他新增发票仍由调用方写流程 GUID。
                .HasSentinel("")
                .HasComment("流程（编号）");
        });

        modelBuilder.Entity<FinaInvoiceDetail>(entity =>
        {
            entity.ToTable("Fina_InvoiceDetail", tb => tb.HasComment("发票明细表"));

            entity.Property(e => e.InvoiceDetailId).HasComment("发票明细编号");
            entity.Property(e => e.Amount).HasComment("金额");
            entity.Property(e => e.ContractId).HasComment("合同编号");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户编号");

            entity.HasOne(d => d.Invoice).WithMany(p => p.FinaInvoiceDetails).HasConstraintName("FK_Fina_InvoiceDetail_Fina_Invoice");
        });

        modelBuilder.Entity<FinaRealCollection>(entity =>
        {
            entity.ToTable("Fina_RealCollection", tb =>
                {
                    tb.HasComment("财务信息-实收表");
                    tb.HasTrigger("InsertRealCollection");
                });

            entity.Property(e => e.RealCollectionId).HasComment("实收（编号）");
            entity.Property(e => e.Amount).HasComment("金额");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.RealCollectionTime).HasComment("收款日期");
            entity.Property(e => e.Title).HasComment("实收款项");
        });

        modelBuilder.Entity<FinaRealPayable>(entity =>
        {
            entity.ToTable("Fina_RealPayable", tb =>
                {
                    tb.HasComment("实付款数据表");
                    tb.HasTrigger("InsertRealPayable");
                });

            entity.Property(e => e.RealPayableId).HasComment("实付（编号 ) ");
            entity.Property(e => e.Amount).HasComment("金额");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.InstitutionId).HasComment("付款机构");
            entity.Property(e => e.PayableTarget).HasComment("收款对象");
            entity.Property(e => e.PayableTime).HasComment("付款日期");
            entity.Property(e => e.RealPayableWay).HasComment("付款方式（银行转账、现金、支票）");
            entity.Property(e => e.Title).HasComment("实付款项");
        });

        modelBuilder.Entity<FlowBaseInfo>(entity =>
        {
            entity.HasKey(e => e.FlowId).HasName("PK_Dim_Flow");

            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.FormType).WithMany(p => p.FlowBaseInfos)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Dim_Flow_Dim_FormType");
        });

        modelBuilder.Entity<FlowDealTransation>(entity =>
        {
            entity.Property(e => e.TransationId).HasComment("处理编号");
            entity.Property(e => e.CompleteTime).HasComment("完成时间");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户编号");
            entity.Property(e => e.DealFlag).HasComment("已处理标识，如1,2,3,4,5，表示多少个人已经处理");
            entity.Property(e => e.DealUser).HasComment("已经处理的用户");
            entity.Property(e => e.FlowId).HasComment("流程编号");
            entity.Property(e => e.IsCurrentDeal).HasComment("是否是当前处理记录");
            entity.Property(e => e.NodeId).HasComment("流程节点");
            entity.Property(e => e.Reader).HasComment("读者，允许查阅模块信息");
            entity.Property(e => e.ToDoUser).HasComment("待处理用户");
            entity.Property(e => e.TransationGuid).HasComment("流程处理的UGID，与各模块的基本信息关联");

            entity.HasOne(d => d.Flow).WithMany(p => p.FlowDealTransations).HasConstraintName("FK_Flow_DealTransation_Flow_BaseInfo");

            entity.HasOne(d => d.Node).WithMany(p => p.FlowDealTransations).HasConstraintName("FK_Flow_DealTransation_Dim_Node");
        });

        modelBuilder.Entity<FlowFormType>(entity =>
        {
            entity.HasKey(e => e.FormTypeId).HasName("PK_Dim_FlowType");

            entity.Property(e => e.FormTypeId).HasComment("表单类型编号");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户编号");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.FormTypeName).HasComment("表单类型名称");
            entity.Property(e => e.ModuleId).HasComment("模块编号");
            entity.Property(e => e.ServiceTypeId).HasComment("服务类型编号");
        });

        modelBuilder.Entity<FlowNode>(entity =>
        {
            entity.HasKey(e => e.NodeId).HasName("PK_Dim_Node");

            entity.Property(e => e.NodeId).HasComment("节点编号");
            entity.Property(e => e.CirculationMethod).HasComment("流转方法：默认或选择");
            entity.Property(e => e.CirculationRule).HasComment("流转规则：单人或多人");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.FlowId).HasComment("流程编号");
            entity.Property(e => e.IsCreateNumber).HasComment("是否生成编号");
            entity.Property(e => e.NextNode).HasComment("下一步节点编号，多个编号用逗号分隔");
            entity.Property(e => e.NodeName).HasComment("节点名称");
            entity.Property(e => e.Roles).HasComment("处理角色，多个角色用逗号分隔");
            entity.Property(e => e.SendEmail)
                .HasDefaultValue(false)
                .HasComment("是否发送邮件");
            entity.Property(e => e.SendSms)
                .HasDefaultValue(false)
                .HasComment("是否发送短信");
            entity.Property(e => e.Sort).HasComment("排序号");
            entity.Property(e => e.Status).HasComment("状态");
            entity.Property(e => e.Users).HasComment("处理用户，多个用户用逗号分隔");

            entity.HasOne(d => d.Flow).WithMany(p => p.FlowNodes)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Dim_Node_Dim_Flow");
        });

        modelBuilder.Entity<FlowOpinion>(entity =>
        {
            entity.Property(e => e.OpinionId).HasComment("意见编号");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.Opinion).HasComment("意见内容");
            entity.Property(e => e.TransationId).HasComment("处理流程编号");
            entity.Property(e => e.UserId).HasComment("用户编号");

            entity.HasOne(d => d.Transation).WithMany(p => p.FlowOpinions).HasConstraintName("FK_Flow_Opinion_Flow_DealTransation");
        });

        modelBuilder.Entity<MessageReadStatus>(entity =>
        {
            entity.Property(e => e.GroupId).HasComment("其实就是项目ID，ProjectID");
            entity.Property(e => e.MessageReadStatusId).ValueGeneratedOnAdd();
        });

        modelBuilder.Entity<PersDailyReport>(entity =>
        {
            entity.Property(e => e.DailyReportId).HasComment("日报编号");
            entity.Property(e => e.CreateDateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.DepartmentId).HasComment("所在部门编号");
            entity.Property(e => e.EndTime).HasComment("结束时间");
            entity.Property(e => e.Feedback).HasComment("反馈内容");
            entity.Property(e => e.ReportContent).HasComment("报告内容");
            entity.Property(e => e.ReportDate).HasComment("报告日期");
            entity.Property(e => e.ReportType).HasComment("报告类型");
            entity.Property(e => e.ReviewDateTime).HasComment("审阅时间");
            entity.Property(e => e.ReviewFlag).HasComment("审阅标志");
            entity.Property(e => e.ReviewUserId)
                .IsFixedLength()
                .HasComment("审阅用户编号");
            entity.Property(e => e.StartTime).HasComment("开始时间");
            entity.Property(e => e.UserId).HasComment("用户编号");

            entity.HasOne(d => d.User).WithMany(p => p.PersDailyReports)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Pers_DailyReport_Sys_User");
        });

        modelBuilder.Entity<PersEmployInfo>(entity =>
        {
            entity.Property(e => e.EmployId).HasComment("雇佣编号");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.DepartmentId).HasComment("部门编号");
            entity.Property(e => e.EndTime).HasComment("结束时间");
            entity.Property(e => e.HireTime).HasComment("雇佣时间");
            entity.Property(e => e.StartTime).HasComment("开始时间");
            entity.Property(e => e.UserId).HasComment("用户编号");

            entity.HasOne(d => d.User).WithMany(p => p.PersEmployInfos).HasConstraintName("FK_Pers_EmployInfo_Sys_User");
        });

        modelBuilder.Entity<PersPositionChange>(entity =>
        {
            entity.Property(e => e.PositionChangeId).HasComment("职位变更编号");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.DepartmentId).HasComment("部门编号");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.PositionId).HasComment("职位编号");
            entity.Property(e => e.ReviewDesc).HasComment("评估结果");
            entity.Property(e => e.ReviewFlag).HasComment("审批标志");
            entity.Property(e => e.ReviewTime).HasComment("审批时间");
            entity.Property(e => e.ReviewUserId).HasComment("审批人");
            entity.Property(e => e.UserId).HasComment("用户编号");

            entity.HasOne(d => d.Position).WithMany(p => p.PersPositionChanges).HasConstraintName("FK_Pers_PositionChange_Sys_Position");

            entity.HasOne(d => d.User).WithMany(p => p.PersPositionChanges)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Pers_PositionChange_Sys_User");
        });

        modelBuilder.Entity<ProjBaseInfo>(entity =>
        {
            entity.ToTable("Proj_BaseInfo", tb =>
                {
                    tb.HasTrigger("InsertProjectName");
                    tb.HasTrigger("UpadateProjectName");
                    tb.HasTrigger("trg_Projectbaseinfo_Update");
                });

            entity.Property(e => e.ProjectId).HasComment("项目编号");
            entity.Property(e => e.Annual)
                .IsFixedLength()
                .HasComment("年度");
            entity.Property(e => e.AssistantUserIds).HasComment("项目助理");
            entity.Property(e => e.BbsformId).HasComment("论坛编号");
            entity.Property(e => e.BeginTime).HasComment("开始时间");
            entity.Property(e => e.ChannelId).HasComment("销售渠道");
            entity.Property(e => e.CompleteTime).HasComment("完成时间");
            entity.Property(e => e.ContractId).HasComment("合同编号");
            entity.Property(e => e.CustomerIds).HasComment("客户编号");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.EditorId).HasComment("编辑");
            entity.Property(e => e.FinishTime).HasComment("结束时间");
            entity.Property(e => e.InstitutionId).HasComment("机构编号");
            entity.Property(e => e.Name).HasComment("项目名称");
            entity.Property(e => e.OrganizationId).HasComment("组织编号");
            entity.Property(e => e.ReaderId).HasComment("读者");
            entity.Property(e => e.ReferenceId).HasComment("地域");
            entity.Property(e => e.SalesUserId).HasComment("销售/开发人员");
            entity.Property(e => e.SequenceNumber).HasComment("顺序号");
            entity.Property(e => e.ServiceTargetIds).HasComment("服务对象");
            entity.Property(e => e.ServiceTypeId).HasComment("服务类型编号");
            entity.Property(e => e.Status).HasComment("状态");
            entity.Property(e => e.TransationGuid).HasComment("项目流程编号");
            entity.Property(e => e.WorkMethod).HasComment("工作方式");
        });

        modelBuilder.Entity<ProjChatMessage>(entity =>
        {
            entity.ToTable("Proj_ChatMessage", tb => tb.HasComment("记录项目聊天记录"));

            entity.Property(e => e.IsDelivered).HasComment("是否投送");
            entity.Property(e => e.IsRead).HasComment("是否已读");
            entity.Property(e => e.SenderName).HasComment("发送者名字");

            entity.HasOne(d => d.Group).WithMany(p => p.ProjChatMessages).HasConstraintName("FK_Proj_ChatMessage_Proj_BaseInfo");

            entity.HasOne(d => d.Receiver).WithMany(p => p.ProjChatMessageReceivers).HasConstraintName("FK_Proj_ChatMessage_Sys_User1");

            entity.HasOne(d => d.Sender).WithMany(p => p.ProjChatMessageSenders).HasConstraintName("FK_Proj_ChatMessage_Sys_User");
        });

        modelBuilder.Entity<ProjGroupMember>(entity =>
        {
            entity.ToTable("Proj_GroupMembers", tb => tb.HasComment("记录用户和项目的关系，标记用户是否可读、可编辑项目已经该用户在项目的作用，此表也起到了项目群聊的关联用户，projectid于GroupId相同"));

            entity.Property(e => e.ProjectId).HasComment("ProjectID其实就是GroupId");

            entity.HasOne(d => d.Project).WithMany(p => p.ProjGroupMembers).HasConstraintName("FK_Proj_GroupMembers_Proj_BaseInfo");

            entity.HasOne(d => d.User).WithMany(p => p.ProjGroupMembers).HasConstraintName("FK_Proj_GroupMembers_Sys_User");
        });

        modelBuilder.Entity<ProjMessageReadStatus>(entity =>
        {
            entity.ToTable("Proj_MessageReadStatus", tb => tb.HasComment("项目群组聊天已读时间"));

            entity.HasOne(d => d.Group).WithMany(p => p.ProjMessageReadStatuses).HasConstraintName("FK_Proj_MessageReadStatus_Proj_BaseInfo");

            entity.HasOne(d => d.Message).WithMany(p => p.ProjMessageReadStatuses).HasConstraintName("FK_Proj_MessageReadStatus_Proj_ChatMessage");

            entity.HasOne(d => d.User).WithMany(p => p.ProjMessageReadStatuses).HasConstraintName("FK_Proj_MessageReadStatus_Sys_User");
        });

        modelBuilder.Entity<ProjUploadTask>(entity =>
        {
            entity.ToTable("Proj_UploadTask", tb => tb.HasComment("文件夹上传任务（断点续传）"));

            entity.Property(e => e.FolderName).HasComment("相对路径前缀");
            entity.Property(e => e.SourcePath).HasComment("本地绝对路径（续传靠它重新枚举）");
            entity.Property(e => e.Status).HasComment("0待传 1上传中 2暂停 3完成 4失败 5取消");
            entity.Property(e => e.TaskType).HasComment("任务域：0=聊天文件夹 1=文件管理文件夹");
            entity.Property(e => e.DoneFiles).HasComment("已完成文件数（由服务端存在性派生）");
            entity.Property(e => e.FailCount).HasComment("连续零进展轮数");
            entity.Property(e => e.LastError).HasComment("最近一次失败原因");
        });

        modelBuilder.Entity<ProjModifyReportLog>(entity =>
        {
            entity.Property(e => e.DocPath).IsFixedLength();
        });

        modelBuilder.Entity<ProjNumberRule>(entity =>
        {
            entity.HasKey(e => e.NumberRoleId).HasName("PK_Proj_NumberRole");

            entity.Property(e => e.NumberRoleId).HasComment("编号");
            entity.Property(e => e.Annual)
                .IsFixedLength()
                .HasComment("年度");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户编号");
            entity.Property(e => e.DigitCapacity).HasComment("顺序号的位数，默认为4位");
            entity.Property(e => e.Expression).HasComment("表达式，用于设置客户的编号显示样式");
            entity.Property(e => e.InitialNumber).HasComment("初始编号");
            entity.Property(e => e.InstitutionId).HasComment("机构代码");
            entity.Property(e => e.MarkName).HasComment("字号");
            entity.Property(e => e.ReferenceId).HasComment("文号");
            entity.Property(e => e.ReserveNumber).HasComment("保留编号");
            entity.Property(e => e.SequenceNumber).HasComment("顺序号");
            entity.Property(e => e.ServiceTypeId).HasComment("服务类型代码");
            entity.Property(e => e.Sort).HasComment("排序号");
        });

        modelBuilder.Entity<ProjReportInfo>(entity =>
        {
            entity.HasKey(e => e.ReportId).HasName("PK_Pro_ReportInfo");

            entity.Property(e => e.TransationGuid).HasComment("报告修改流程GUID");
            entity.Property(e => e.ReportName).HasMaxLength(200);

            entity.HasOne(d => d.Project).WithMany(p => p.ProjReportInfos)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Proj_ReportInfo_Proj_BaseInfo");
        });

        modelBuilder.Entity<ProjSignReport>(entity =>
        {
            entity.Property(e => e.Opinion).HasComment("修改意见");
            entity.Property(e => e.SignTime).HasComment("签字时间");
            entity.Property(e => e.Title).HasComment("修改名称");

            entity.HasOne(d => d.Report).WithMany(p => p.ProjSignReports)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Rep_SignReport_Pro_ReportInfo");
        });

        modelBuilder.Entity<ProjTaskInfo>(entity =>
        {
            entity.Property(e => e.TaskInfoId)
                .ValueGeneratedNever()
                .HasComment("主键ID");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建者");
            entity.Property(e => e.Description).HasComment("描述");
            entity.Property(e => e.Name).HasComment("任务名称");
        });

        modelBuilder.Entity<ProjTaskRecord>(entity =>
        {
            entity.Property(e => e.TaskRecordId)
                .ValueGeneratedNever()
                .HasComment("主键");
            entity.Property(e => e.CreateTime).HasComment("单个任务创建的时间(创建项目时产生的任务时间在项目表体现)");
            entity.Property(e => e.Description).HasComment("任务描述");
            entity.Property(e => e.EndTime).HasComment("任务结束时间");
            entity.Property(e => e.Executor).HasComment("执行者");
            entity.Property(e => e.ProjectId).HasComment("所属项目ID");
            entity.Property(e => e.State).HasComment("任务执行状态(未进行，进行中，已完成)");
            entity.Property(e => e.TaskInfoId).HasComment("任务名称ID");
            entity.Property(e => e.TaskTypeId).HasComment("任务类型ID");
            entity.Property(e => e.UpdateUserId).HasComment("修改记录的用户ID(创建用户在项目表体现)");
        });

        modelBuilder.Entity<ProjTaskType>(entity =>
        {
            entity.Property(e => e.TaskTypeId).HasComment("主键ID");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建者ID");
            entity.Property(e => e.Description).HasComment("描述");
            entity.Property(e => e.Name).HasComment("任务类型名称");
            entity.Property(e => e.TaskInfoIdlist).HasComment("任务列表(用逗号分开)");
        });

        modelBuilder.Entity<SysDictionary>(entity =>
        {
            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");
        });

        modelBuilder.Entity<SysInformationDetail>(entity =>
        {
            entity.Property(e => e.DetailId).HasComment("主键");
            entity.Property(e => e.InformationId).HasComment("[外键]主表-通知通告表的主键");
            entity.Property(e => e.ReceiveDateTime).HasComment("接收时间");
            entity.Property(e => e.Status).HasComment("消息状态:1,已发送；2，已接收；3，已读取；");
            entity.Property(e => e.ToUserId).HasComment("接收者ID");
            entity.Property(e => e.ViewDateTime).HasComment("读取时间");

            entity.HasOne(d => d.Information).WithMany(p => p.SysInformationDetails)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Sys_InformationDetail_Sys_Information");
        });

        modelBuilder.Entity<SysInstitution>(entity =>
        {
            entity.HasKey(e => e.InstitutionId).HasName("PK_Dim_Institution");

            entity.Property(e => e.InstitutionId).ValueGeneratedOnAdd();
        });

        modelBuilder.Entity<SysMessage>(entity =>
        {
            entity.ToTable("Sys_Message", tb => tb.HasComment("系统消息"));

            entity.Property(e => e.MessageId).HasComment("消息编号");
            entity.Property(e => e.Category).HasComment("分类");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.LinkUrl).HasComment("模块地址链接");
            entity.Property(e => e.ModuleId).HasComment("模块编号");
            entity.Property(e => e.ReadFlag).HasComment("是否阅读");
            entity.Property(e => e.ShowFlag).HasComment("是否显示");
            entity.Property(e => e.Title).HasComment("名称");
            entity.Property(e => e.UserId).HasComment("通知用户");
        });

        modelBuilder.Entity<SysModule>(entity =>
        {
            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.IsListMenu).HasComment("是否显示到系统菜单树中");
            entity.Property(e => e.IsPublic).HasComment("该模块是否所有人均可访问");
            entity.Property(e => e.NavigateUri).HasComment("对应系统页面名称");
        });

        modelBuilder.Entity<SysOrganization>(entity =>
        {
            entity.HasKey(e => e.OrganizationId).HasName("PK_Dim_Organization");

            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");
        });

        modelBuilder.Entity<SysPosition>(entity =>
        {
            entity.Property(e => e.PositionId).HasComment("职位编号");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.DepartmentId).HasComment("所属部门");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.Name).HasComment("职位名称");
            entity.Property(e => e.Sort).HasComment("排序号");
        });

        modelBuilder.Entity<SysReferenceNumber>(entity =>
        {
            entity.HasKey(e => e.ReferenceId).HasName("PK_Sys_Region");

            entity.ToTable("Sys_ReferenceNumber", tb => tb.HasComment("地域字典表"));

            entity.Property(e => e.ReferenceId).HasComment("文号编号");
            entity.Property(e => e.CreateTime)
                .HasDefaultValueSql("(getdate())")
                .HasComment("创建时间");
            entity.Property(e => e.CreateUserId).HasComment("创建用户");
            entity.Property(e => e.Description).HasComment("说明");
            entity.Property(e => e.Name).HasComment("文号名称");
            entity.Property(e => e.ParentId).HasComment("父文号");
            entity.Property(e => e.ShortName).HasComment("文号简称");
        });

        modelBuilder.Entity<SysRole>(entity =>
        {
            entity.HasKey(e => e.RoleId).HasName("PK_Dim_Role");

            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");
        });

        modelBuilder.Entity<SysRoleModule>(entity =>
        {
            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.Module).WithMany(p => p.SysRoleModules)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Sys_RoleModule_Sys_Module");

            entity.HasOne(d => d.Role).WithMany(p => p.SysRoleModules)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Sys_RoleModule_Sys_Role");
        });

        modelBuilder.Entity<SysUser>(entity =>
        {
            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");
        });

        modelBuilder.Entity<SysUserDingTalk>(entity =>
        {
            entity.ToTable("sys_user_dingtalk", tb => tb.HasComment("钉钉用户与系统用户映射表"));

            entity.Property(e => e.DingTalkUserId).HasComment("钉钉通讯录 userid");
            entity.Property(e => e.DingTalkName).HasComment("钉钉姓名快照");
            entity.Property(e => e.DingTalkDept).HasComment("钉钉部门路径快照");
            entity.Property(e => e.MatchType).HasComment("auto=同步自动匹配 manual=人工绑定");
            entity.Property(e => e.SyncTime).HasComment("最近一次同步/绑定时间");
            entity.Property(e => e.UserId).HasComment("对应 Sys_User.UserID");
            entity.Property(e => e.CreateTime).HasComment("创建时间");
        });

        modelBuilder.Entity<SysUserRole>(entity =>
        {
            entity.Property(e => e.CreateTime).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.Role).WithMany(p => p.SysUserRoles)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Sys_UserRole_Sys_Role");

            entity.HasOne(d => d.User).WithMany(p => p.SysUserRoles)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Sys_UserRole_Sys_User");
        });

        modelBuilder.Entity<TempPay>(entity =>
        {
            entity.Property(e => e.Id).ValueGeneratedOnAdd();
        });

        modelBuilder.Entity<ViewProjectInfo>(entity =>
        {
            entity.ToView("viewProjectInfo");
        });

        modelBuilder.Entity<ViewProjectSettleAmount>(entity =>
        {
            entity.ToView("viewProjectSettleAmount");
        });

        modelBuilder.Entity<ViewTest>(entity =>
        {
            entity.ToView("viewTest");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
