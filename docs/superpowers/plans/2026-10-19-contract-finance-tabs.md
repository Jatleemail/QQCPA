# ContractWindow 应收/应付/已收填写实现计划

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 在合同编辑窗口复刻老系统的应收/应付增删改、已收新增入口与 Tab 级权限控制，并给工具栏补 SVG 图标。

**Architecture:** 新增 `ContractFinanceService` 承载应收/应付的查询、校验、保存、删除与引用拦截；`ContractWindow` 增加每 Tab 的“工具条 + 表格 + 编辑表单”，权限固定使用合同模块码 `002002` 的 9 位子模块码；已收复用财务实收窗口，并通过可选 `contractId` 过滤拆分项目。

**Tech Stack:** .NET 9 WPF、DevExpress 26.1.4（DXImageExtension）、EF Core（SQL Server）、xUnit。

**Spec:** `docs/superpowers/specs/2026-10-19-contract-finance-tabs-design.md`

## Global Constraints

- DevExpress 包版本必须保持 26.1.4，不得浮动到 26.1.5。
- 构建/测试时若 `QQCPA.FileServer.exe` 正在运行，不要构建整个解决方案；只构建 `QQCPA.UITests` 项目。
- 运行后端测试前关闭 `QQCPA.exe`，避免数据库/文件占用。
- 所有中文注释的 `.sql` / `.ps1` 文件必须带 UTF-8 BOM；本计划不新增这类文件。
- 用户未要求提交，执行过程中不执行 `git commit`。

---

### Task 1: ContractFinanceService（TDD）

**Files:**
- Create: `QQCPA/Services/ContractFinanceService.cs`
- Test: `QQCPA.UITests/ContractFinanceServiceTests.cs`

**Interfaces:**
- Produces:
  - `List<ContractReceiveable> ListReceiveables(int contractId)`
  - `string? ValidateReceiveable(string? title, decimal? amount, int? projectId)`
  - `int SaveReceiveable(ContractReceiveable item, int userId)`
  - `string? DeleteReceiveable(int receiveableId)`
  - `List<ContractPayable> ListPayables(int contractId)`
  - `string? ValidatePayable(string? title, decimal? amount)`
  - `int SavePayable(ContractPayable item, int userId)`
  - `string? DeletePayable(int payableId)`

- [ ] **Step 1: Write the failing tests**

Create `QQCPA.UITests/ContractFinanceServiceTests.cs`:

```csharp
using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA App")]
public sealed class ContractFinanceServiceTests : IDisposable
{
    private readonly int _contractId;
    private readonly int _userId;

    public ContractFinanceServiceTests()
    {
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        _userId = Session.CurrentUser!.UserId;

        using var db = new SageLightDbContext();
        var inst = db.SysInstitutions.OrderBy(i => i.InstitutionId).First();
        var contract = new ContractBaseInfo
        {
            Name = "UITEST_CFS_" + Guid.NewGuid().ToString("N")[..8],
            ContractNumber = "CFS-" + Guid.NewGuid().ToString("N")[..8],
            InstitutionId = inst.InstitutionId.ToString(),
            InstitutionName = inst.Name,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _userId
        };
        db.ContractBaseInfos.Add(contract);
        db.SaveChanges();
        _contractId = contract.ContractId;
    }

    [Fact(DisplayName = "TC-CFS-01 应收新增/修改/删除")]
    public void Receiveable_Crud_RoundTrip()
    {
        var id = ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId,
            Title = "首期款",
            Amount = 1200m,
            ProjectId = null
        }, _userId);
        Assert.True(id > 0);

        var saved = ContractFinanceService.ListReceiveables(_contractId).Single(r => r.ReceiveableId == id);
        Assert.Equal("首期款", saved.Title);

        saved.Title = "首期款-改";
        saved.Amount = 1500m;
        ContractFinanceService.SaveReceiveable(saved, _userId);

        var updated = ContractFinanceService.ListReceiveables(_contractId).Single(r => r.ReceiveableId == id);
        Assert.Equal("首期款-改", updated.Title);
        Assert.Equal(1500m, updated.Amount);

        Assert.Null(ContractFinanceService.DeleteReceiveable(id));
        Assert.Empty(ContractFinanceService.ListReceiveables(_contractId));
    }

    [Fact(DisplayName = "TC-CFS-02 应付新增/修改/删除")]
    public void Payable_Crud_RoundTrip()
    {
        var id = ContractFinanceService.SavePayable(new ContractPayable
        {
            ContractId = _contractId,
            Title = "渠道费",
            Amount = 800m
        }, _userId);
        Assert.True(id > 0);

        var saved = ContractFinanceService.ListPayables(_contractId).Single(p => p.PayableId == id);
        saved.Title = "渠道费-改";
        ContractFinanceService.SavePayable(saved, _userId);

        Assert.Equal("渠道费-改",
            ContractFinanceService.ListPayables(_contractId).Single(p => p.PayableId == id).Title);
        Assert.Null(ContractFinanceService.DeletePayable(id));
        Assert.Empty(ContractFinanceService.ListPayables(_contractId));
    }

    [Fact(DisplayName = "TC-CFS-03 应收/应付校验")]
    public void Validations_ReturnMessages()
    {
        Assert.Equal("请填写应收内容", ContractFinanceService.ValidateReceiveable("", 10m, 1));
        Assert.Equal("请填写金额", ContractFinanceService.ValidateReceiveable("x", null, 1));
        Assert.Equal("金额不能小于 0", ContractFinanceService.ValidateReceiveable("x", -1m, 1));
        Assert.Equal("请选择项目", ContractFinanceService.ValidateReceiveable("x", 1m, null));
        Assert.Null(ContractFinanceService.ValidateReceiveable("x", 0m, 1));

        Assert.Equal("请填写应付内容", ContractFinanceService.ValidatePayable("", 10m));
        Assert.Equal("请填写金额", ContractFinanceService.ValidatePayable("x", null));
        Assert.Equal("金额不能小于 0", ContractFinanceService.ValidatePayable("x", -1m));
        Assert.Null(ContractFinanceService.ValidatePayable("x", 0m));
    }

    [Fact(DisplayName = "TC-CFS-04 合同已有已收时禁止删除应收")]
    public void DeleteReceiveable_Blocked_WhenReceivedExists()
    {
        var recId = ContractFinanceService.SaveReceiveable(new ContractReceiveable
        {
            ContractId = _contractId, Title = "应收", Amount = 100m
        }, _userId);

        using (var db = new SageLightDbContext())
        {
            db.FinaHasReceiveds.Add(new FinaHasReceived
            {
                ContractId = _contractId,
                Title = "已收",
                Amount = 100m,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            });
            db.SaveChanges();
        }

        Assert.Equal("该应收信息已被使用，不能删除",
            ContractFinanceService.DeleteReceiveable(recId));
        Assert.Single(ContractFinanceService.ListReceiveables(_contractId));
    }

    [Fact(DisplayName = "TC-CFS-05 合同已有已付时禁止删除应付")]
    public void DeletePayable_Blocked_WhenHasPayableExists()
    {
        var payId = ContractFinanceService.SavePayable(new ContractPayable
        {
            ContractId = _contractId, Title = "应付", Amount = 100m
        }, _userId);

        using (var db = new SageLightDbContext())
        {
            db.FinaHasPayables.Add(new FinaHasPayable
            {
                ContractId = _contractId,
                Title = "已付",
                Amount = 100m,
                CreateTime = DateTime.Now,
                CreateUserId = _userId
            });
            db.SaveChanges();
        }

        Assert.Equal("该应付信息已被使用，不能删除",
            ContractFinanceService.DeletePayable(payId));
        Assert.Single(ContractFinanceService.ListPayables(_contractId));
    }

    public void Dispose()
    {
        using var db = new SageLightDbContext();
        db.FinaHasReceiveds.RemoveRange(db.FinaHasReceiveds.Where(h => h.ContractId == _contractId));
        db.FinaHasPayables.RemoveRange(db.FinaHasPayables.Where(h => h.ContractId == _contractId));
        db.ContractReceiveables.RemoveRange(db.ContractReceiveables.Where(r => r.ContractId == _contractId));
        db.ContractPayables.RemoveRange(db.ContractPayables.Where(p => p.ContractId == _contractId));
        var c = db.ContractBaseInfos.Find(_contractId);
        if (c != null) db.ContractBaseInfos.Remove(c);
        db.SaveChanges();
    }
}
```

- [ ] **Step 2: Run tests to verify they fail**

```bash
cd /c/Work/Project/QQCPA
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ContractFinanceServiceTests" -v minimal
```

Expected: 编译失败，提示 `QQCPA.Services.ContractFinanceService` 不存在。

- [ ] **Step 3: Implement the service**

Create `QQCPA/Services/ContractFinanceService.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.Linq;
using QQCPA.Data;
using QQCPA.Models;

namespace QQCPA.Services;

/// <summary>
/// 合同应收/应付的读取、校验、保存与删除。
/// 写操作使用独立 DbContext，避免与合同基本信息的编辑上下文互相污染。
/// </summary>
public static class ContractFinanceService
{
    #region 应收

    public static List<ContractReceiveable> ListReceiveables(int contractId)
    {
        using var db = new SageLightDbContext();
        return db.ContractReceiveables
            .Where(r => r.ContractId == contractId)
            .OrderByDescending(r => r.CreateTime)
            .ThenByDescending(r => r.ReceiveableId)
            .ToList();
    }

    public static string? ValidateReceiveable(string? title, decimal? amount, int? projectId)
    {
        if (string.IsNullOrWhiteSpace(title)) return "请填写应收内容";
        if (amount == null) return "请填写金额";
        if (amount < 0) return "金额不能小于 0";
        if (projectId == null) return "请选择项目";
        return null;
    }

    /// <summary>新增（ReceiveableId == 0）或修改应收，返回主键。</summary>
    public static int SaveReceiveable(ContractReceiveable item, int userId)
    {
        using var db = new SageLightDbContext();

        if (item.ReceiveableId <= 0)
        {
            item.CreateTime = DateTime.Now;
            item.CreateUserId = userId;
            db.ContractReceiveables.Add(item);
            db.SaveChanges();
            return item.ReceiveableId;
        }

        var entity = db.ContractReceiveables.Find(item.ReceiveableId)
            ?? throw new InvalidOperationException("应收信息不存在");
        entity.ContractId = item.ContractId;
        entity.ProjectId = item.ProjectId;
        entity.Title = item.Title;
        entity.Amount = item.Amount;
        entity.BeginTime = item.BeginTime;
        entity.EndTime = item.EndTime;
        entity.ReceiveableType = item.ReceiveableType;
        entity.Description = item.Description;
        entity.ChangeUserId = userId;
        db.SaveChanges();
        return entity.ReceiveableId;
    }

    /// <summary>删除应收；合同下存在任意已收记录时拒绝（复刻老系统 CanDeleteProcedure）。</summary>
    public static string? DeleteReceiveable(int receiveableId)
    {
        using var db = new SageLightDbContext();
        var entity = db.ContractReceiveables.Find(receiveableId);
        if (entity == null) return "应收信息不存在";
        if (db.FinaHasReceiveds.Any(h => h.ContractId == entity.ContractId))
            return "该应收信息已被使用，不能删除";

        db.ContractReceiveables.Remove(entity);
        db.SaveChanges();
        return null;
    }

    #endregion

    #region 应付

    public static List<ContractPayable> ListPayables(int contractId)
    {
        using var db = new SageLightDbContext();
        return db.ContractPayables
            .Where(p => p.ContractId == contractId)
            .OrderByDescending(p => p.CreateTime)
            .ThenByDescending(p => p.PayableId)
            .ToList();
    }

    public static string? ValidatePayable(string? title, decimal? amount)
    {
        if (string.IsNullOrWhiteSpace(title)) return "请填写应付内容";
        if (amount == null) return "请填写金额";
        if (amount < 0) return "金额不能小于 0";
        return null;
    }

    /// <summary>新增（PayableId == 0）或修改应付，返回主键。</summary>
    public static int SavePayable(ContractPayable item, int userId)
    {
        using var db = new SageLightDbContext();

        if (item.PayableId <= 0)
        {
            item.CreateTime = DateTime.Now;
            item.CreateUserId = userId;
            db.ContractPayables.Add(item);
            db.SaveChanges();
            return item.PayableId;
        }

        var entity = db.ContractPayables.Find(item.PayableId)
            ?? throw new InvalidOperationException("应付信息不存在");
        entity.ContractId = item.ContractId;
        entity.ProjectId = item.ProjectId;
        entity.Title = item.Title;
        entity.Amount = item.Amount;
        entity.AccountPayableType = item.AccountPayableType;
        entity.AccountPayableWay = item.AccountPayableWay;
        entity.Description = item.Description;
        db.SaveChanges();
        return entity.PayableId;
    }

    /// <summary>删除应付；合同下存在任意已付记录时拒绝（复刻老系统 CanDeleteProcedure）。</summary>
    public static string? DeletePayable(int payableId)
    {
        using var db = new SageLightDbContext();
        var entity = db.ContractPayables.Find(payableId);
        if (entity == null) return "应付信息不存在";
        if (entity.ContractId is int contractId
            && db.FinaHasPayables.Any(h => h.ContractId == contractId))
            return "该应付信息已被使用，不能删除";

        db.ContractPayables.Remove(entity);
        db.SaveChanges();
        return null;
    }

    #endregion
}
```

- [ ] **Step 4: Run tests to verify they pass**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ContractFinanceServiceTests" -v minimal
```

Expected: 5 个测试全部通过。

---

### Task 2: ContractWindow XAML（图标、应收/应付表单、已收入口）

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml`

**Interfaces:**
- Produces XAML 控件名（code-behind 依赖）：
  - 主工具栏：`BtnToolbarCreate/Modify/Delete/Save/Cancel`
  - 应收：`BtnRecCreate/BtnRecModify/BtnRecDelete/BtnRecSave/BtnRecCancel`、`gridReceiveable`、`TxtRecTitle`、`TxtRecProjectName`、`BtnRecSelectProject`、`TxtRecAmount`、`DatRecBegin`、`DatRecEnd`、`CmbRecType`、`TxtRecDescription`
  - 应付：`BtnPayCreate/BtnPayModify/BtnPayDelete/BtnPaySave/BtnPayCancel`、`gridPayable`、`TxtPayTitle`、`TxtPayProjectName`、`BtnPaySelectProject`、`TxtPayAmount`、`CmbPayType`、`CmbPayWay`、`TxtPayDescription`
  - 已收：`BtnHasReceivedCreate`、`gridHasReceived`

- [ ] **Step 1: 主工具栏按钮宽度改为 72**

把第 25–30 行的 5 个 `dx:SimpleButton` 的 `Width="58"` 全部改为 `Width="72"`。

- [ ] **Step 2: 替换应收 Tab 内容**

把第 114–141 行的 `TabItem tabReceiveable` 整体替换为：

```xml
<TabItem x:Name="tabReceiveable" Header="应收信息" IsEnabled="False">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <Border Grid.Row="0" Background="#FFF0F0F0" BorderBrush="#FFD0D0D0" BorderThickness="0,0,0,1" Padding="4,3">
            <StackPanel Orientation="Horizontal">
                <dx:SimpleButton x:Name="BtnRecCreate" Content="新增" Width="72" Height="26" Margin="2,0" Click="RecCreate_Click"/>
                <dx:SimpleButton x:Name="BtnRecModify" Content="修改" Width="72" Height="26" Margin="2,0" Click="RecModify_Click"/>
                <dx:SimpleButton x:Name="BtnRecDelete" Content="删除" Width="72" Height="26" Margin="2,0" Click="RecDelete_Click"/>
                <Separator Margin="6,2" Width="1" Background="#FFD0D0D0"/>
                <dx:SimpleButton x:Name="BtnRecSave" Content="保存" Width="72" Height="26" Margin="2,0" IsEnabled="False" Click="RecSave_Click"/>
                <dx:SimpleButton x:Name="BtnRecCancel" Content="取消" Width="72" Height="26" Margin="2,0" IsEnabled="False" Click="RecCancel_Click"/>
            </StackPanel>
        </Border>

        <dxg:GridControl x:Name="gridReceiveable" Grid.Row="1" Margin="5">
            <dxg:GridControl.View>
                <dxg:TableView ShowGroupPanel="False" AllowEditing="False" NavigationStyle="Row" ShowIndicator="False"
                               FocusedRowChanged="GridReceiveable_FocusedRowChanged"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Title" Header="应收内容" Width="180"/>
                <dxg:GridColumn FieldName="ProjectDisplay" Header="项目" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings DisplayFormat="N2"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="BeginTime" Header="开始时间" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="EndTime" Header="结束时间" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="ReceiveableTypeDisplay" Header="收款类型" Width="100"/>
                <dxg:GridColumn FieldName="Description" Header="说明" Width="200"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>

        <Grid Grid.Row="2" Margin="10,6">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
            </Grid.ColumnDefinitions>

            <TextBlock Grid.Row="0" Grid.Column="0" Text="*应收内容" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="0" Grid.Column="1" x:Name="TxtRecTitle" Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="0" Grid.Column="2" Text="*项目" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <Grid Grid.Row="0" Grid.Column="3" Margin="4,4">
                <dxe:TextEdit x:Name="TxtRecProjectName" Height="26" IsEnabled="False"/>
                <dx:SimpleButton x:Name="BtnRecSelectProject" Width="24" Height="24" HorizontalAlignment="Right"
                                 IsEnabled="False" Click="BtnRecSelectProject_Click"/>
            </Grid>

            <TextBlock Grid.Row="1" Grid.Column="0" Text="*金额" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="1" Grid.Column="1" x:Name="TxtRecAmount" Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="1" Grid.Column="2" Text="收款类型" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:ComboBoxEdit Grid.Row="1" Grid.Column="3" x:Name="CmbRecType" Height="26" Margin="4,4"
                              IsTextEditable="False" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="0" Text="开始时间" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:DateEdit Grid.Row="2" Grid.Column="1" x:Name="DatRecBegin" Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="2" Text="结束时间" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:DateEdit Grid.Row="2" Grid.Column="3" x:Name="DatRecEnd" Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="3" Grid.Column="0" Text="说明" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="3" Grid.Column="1" Grid.ColumnSpan="3" x:Name="TxtRecDescription" Height="26" Margin="4,4" IsEnabled="False"/>
        </Grid>
    </Grid>
</TabItem>
```

- [ ] **Step 3: 替换应付 Tab 内容**

把第 144–162 行的 `TabItem tabPayable` 整体替换为：

```xml
<TabItem x:Name="tabPayable" Header="应付信息" IsEnabled="False">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <Border Grid.Row="0" Background="#FFF0F0F0" BorderBrush="#FFD0D0D0" BorderThickness="0,0,0,1" Padding="4,3">
            <StackPanel Orientation="Horizontal">
                <dx:SimpleButton x:Name="BtnPayCreate" Content="新增" Width="72" Height="26" Margin="2,0" Click="PayCreate_Click"/>
                <dx:SimpleButton x:Name="BtnPayModify" Content="修改" Width="72" Height="26" Margin="2,0" Click="PayModify_Click"/>
                <dx:SimpleButton x:Name="BtnPayDelete" Content="删除" Width="72" Height="26" Margin="2,0" Click="PayDelete_Click"/>
                <Separator Margin="6,2" Width="1" Background="#FFD0D0D0"/>
                <dx:SimpleButton x:Name="BtnPaySave" Content="保存" Width="72" Height="26" Margin="2,0" IsEnabled="False" Click="PaySave_Click"/>
                <dx:SimpleButton x:Name="BtnPayCancel" Content="取消" Width="72" Height="26" Margin="2,0" IsEnabled="False" Click="PayCancel_Click"/>
            </StackPanel>
        </Border>

        <dxg:GridControl x:Name="gridPayable" Grid.Row="1" Margin="5">
            <dxg:GridControl.View>
                <dxg:TableView ShowGroupPanel="False" AllowEditing="False" NavigationStyle="Row" ShowIndicator="False"
                               FocusedRowChanged="GridPayable_FocusedRowChanged"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Title" Header="应付内容" Width="180"/>
                <dxg:GridColumn FieldName="ProjectDisplay" Header="项目" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings DisplayFormat="N2"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="AccountPayableTypeDisplay" Header="付款类型" Width="110"/>
                <dxg:GridColumn FieldName="AccountPayableWayDisplay" Header="付款方式" Width="100"/>
                <dxg:GridColumn FieldName="Description" Header="说明" Width="200"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>

        <Grid Grid.Row="2" Margin="10,6">
            <Grid.RowDefinitions>
                <RowDefinition Height="Auto"/><RowDefinition Height="Auto"/><RowDefinition Height="Auto"/>
            </Grid.RowDefinitions>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
                <ColumnDefinition Width="80"/><ColumnDefinition Width="*"/>
            </Grid.ColumnDefinitions>

            <TextBlock Grid.Row="0" Grid.Column="0" Text="*应付内容" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="0" Grid.Column="1" x:Name="TxtPayTitle" Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="0" Grid.Column="2" Text="项目" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <Grid Grid.Row="0" Grid.Column="3" Margin="4,4">
                <dxe:TextEdit x:Name="TxtPayProjectName" Height="26" IsEnabled="False"/>
                <dx:SimpleButton x:Name="BtnPaySelectProject" Width="24" Height="24" HorizontalAlignment="Right"
                                 IsEnabled="False" Click="BtnPaySelectProject_Click"/>
            </Grid>

            <TextBlock Grid.Row="1" Grid.Column="0" Text="*金额" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="1" Grid.Column="1" x:Name="TxtPayAmount" Height="26" Margin="4,4" IsEnabled="False"/>

            <TextBlock Grid.Row="1" Grid.Column="2" Text="付款类型" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:ComboBoxEdit Grid.Row="1" Grid.Column="3" x:Name="CmbPayType" Height="26" Margin="4,4"
                              IsTextEditable="False" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="0" Text="付款方式" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:ComboBoxEdit Grid.Row="2" Grid.Column="1" x:Name="CmbPayWay" Height="26" Margin="4,4"
                              IsTextEditable="False" IsEnabled="False"/>

            <TextBlock Grid.Row="2" Grid.Column="2" Text="说明" VerticalAlignment="Center" HorizontalAlignment="Right" Margin="0,4"/>
            <dxe:TextEdit Grid.Row="2" Grid.Column="3" x:Name="TxtPayDescription" Height="26" Margin="4,4" IsEnabled="False"/>
        </Grid>
    </Grid>
</TabItem>
```

- [ ] **Step 4: 给已收 Tab 增加新增入口**

把第 165–186 行的 `TabItem tabHasReceived` 整体替换为：

```xml
<TabItem x:Name="tabHasReceived" Header="已收信息" IsEnabled="False">
    <Grid>
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
        </Grid.RowDefinitions>

        <Border Grid.Row="0" Background="#FFF0F0F0" BorderBrush="#FFD0D0D0" BorderThickness="0,0,0,1" Padding="4,3">
            <StackPanel Orientation="Horizontal">
                <dx:SimpleButton x:Name="BtnHasReceivedCreate" Content="新增已收" Width="96" Height="26" Margin="2,0"
                                 Click="BtnHasReceivedCreate_Click"/>
            </StackPanel>
        </Border>

        <dxg:GridControl x:Name="gridHasReceived" Grid.Row="1" Margin="5">
            <dxg:GridControl.View>
                <dxg:TableView ShowGroupPanel="False" AllowEditing="False" NavigationStyle="Row" ShowIndicator="False"/>
            </dxg:GridControl.View>
            <dxg:GridControl.Columns>
                <dxg:GridColumn FieldName="Title" Header="已收内容" Width="180"/>
                <dxg:GridColumn FieldName="Amount" Header="金额" Width="120">
                    <dxg:GridColumn.EditSettings>
                        <dxe:TextEditSettings DisplayFormat="N2"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="ProjectId" Header="项目" Width="80"/>
                <dxg:GridColumn FieldName="PaymentsReceivedDate" Header="收款日期" Width="100">
                    <dxg:GridColumn.EditSettings>
                        <dxe:DateEditSettings DisplayFormat="yyyy-MM-dd"/>
                    </dxg:GridColumn.EditSettings>
                </dxg:GridColumn>
                <dxg:GridColumn FieldName="Description" Header="说明" Width="200"/>
            </dxg:GridControl.Columns>
        </dxg:GridControl>
    </Grid>
</TabItem>
```

---

### Task 3: ContractWindow code-behind（权限、图标、字典、加载和状态机）

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs`

**Interfaces:**
- Consumes: Task 1 的 `ContractFinanceService`；Task 2 的控件名。
- Produces: `Rec*/Pay*` 事件处理器（Task 4/5 实现），`LoadReceiveable/LoadPayable` 使用展示行。

- [ ] **Step 1: 补 using 和字段**

在文件顶部补充：

```csharp
using System.ComponentModel;
using System.Windows.Media;
using QQCPA.Config;
using QQCPA.Services;
```

在类字段区加入：

```csharp
private const string DefaultContractModuleCode = "002002";
private readonly string _contractModuleCode;
private bool _hasSavedChanges;
private bool _suppressTabGuard;

private bool _recEditing;
private bool _recIsNew;
private int _recEditId;
private int? _recProjectId;

private bool _payEditing;
private bool _payIsNew;
private int _payEditId;
private int? _payProjectId;

private List<SysDictionary> _receiveableTypes = new();
private List<SysDictionary> _payableTypes = new();

public bool HasSavedChanges => _hasSavedChanges;
```

- [ ] **Step 2: 构造函数中初始化模块码、字典和图标**

在构造函数 `InitializeComponent();` 之后插入：

```csharp
_contractModuleCode = ResolveContractModuleCode();
ApplyToolbarIcons();
LoadFinanceDictionaries();
```

并在类末尾加入：

```csharp
private static string ResolveContractModuleCode()
{
    try
    {
        if (DataConfigModel.Instance.ModuleIDByPage.TryGetValue("ContractPage", out var code)
            && !string.IsNullOrWhiteSpace(code))
            return code;
    }
    catch
    {
        // 配置缺失时回退到常量
    }
    return DefaultContractModuleCode;
}

private static ImageSource LoadIcon(string resourcePath)
    => new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
       ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");

private void ApplyToolbarIcons()
{
    BtnToolbarCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
    BtnToolbarModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
    BtnToolbarDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
    BtnToolbarSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
    BtnToolbarCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");

    BtnRecCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
    BtnRecModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
    BtnRecDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
    BtnRecSave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
    BtnRecCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
    BtnRecSelectProject.Glyph = LoadIcon("svgimages/xaf/action_search.svg");

    BtnPayCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");
    BtnPayModify.Glyph = LoadIcon("svgimages/xaf/action_edit.svg");
    BtnPayDelete.Glyph = LoadIcon("svgimages/xaf/action_delete.svg");
    BtnPaySave.Glyph = LoadIcon("svgimages/xaf/action_save.svg");
    BtnPayCancel.Glyph = LoadIcon("svgimages/xaf/action_cancel.svg");
    BtnPaySelectProject.Glyph = LoadIcon("svgimages/xaf/action_search.svg");

    BtnHasReceivedCreate.Glyph = LoadIcon("svgimages/xaf/action_new.svg");

    foreach (var btn in new[]
    {
        BtnToolbarCreate, BtnToolbarModify, BtnToolbarDelete, BtnToolbarSave, BtnToolbarCancel,
        BtnRecCreate, BtnRecModify, BtnRecDelete, BtnRecSave, BtnRecCancel,
        BtnPayCreate, BtnPayModify, BtnPayDelete, BtnPaySave, BtnPayCancel,
        BtnHasReceivedCreate
    })
    {
        btn.GlyphWidth = 16;
        btn.GlyphHeight = 16;
    }

    BtnRecSelectProject.GlyphWidth = 14;
    BtnRecSelectProject.GlyphHeight = 14;
    BtnPaySelectProject.GlyphWidth = 14;
    BtnPaySelectProject.GlyphHeight = 14;
}

private void LoadFinanceDictionaries()
{
    _receiveableTypes = _db.SysDictionaries
        .Where(d => d.TableName == "Fina_RealCollection" && d.Type == "RealCollectionType")
        .OrderBy(d => d.Sort).ToList();
    _payableTypes = _db.SysDictionaries
        .Where(d => d.TableName == "Fina_HasPayableType" && d.Type == "HasPayableType")
        .OrderBy(d => d.Sort).ToList();

    CmbRecType.ItemsSource = _receiveableTypes;
    CmbRecType.DisplayMember = "Name";
    CmbPayType.ItemsSource = _payableTypes;
    CmbPayType.DisplayMember = "Name";
    CmbPayWay.ItemsSource = _receiveableTypes;
    CmbPayWay.DisplayMember = "Name";
}
```

- [ ] **Step 3: 替换 ApplyPermissions**

将现有 `ApplyPermissions` 替换为：

```csharp
private bool PermissionBypassed => Session.CurrentUser == null;

private void ApplyPermissions()
{
    // 基本信息（保持原有 001 权限语义）
    string baseCode = _contractModuleCode + "001";
    bool canCreate = PermissionBypassed || Session.CanCreate(baseCode);
    bool canModify = PermissionBypassed || Session.CanModify(baseCode);
    bool canDelete = PermissionBypassed || Session.CanDelete(baseCode);

    BtnToolbarCreate.Tag = canCreate;
    BtnToolbarModify.Tag = canModify;
    BtnToolbarDelete.Tag = canDelete;
    BtnToolbarSave.Tag = canCreate || canModify;
    BtnToolbarCancel.Tag = canCreate || canModify;

    // Tab 可见性（CanLook）
    tabReceiveable.Visibility = CanLookTab("002") ? Visibility.Visible : Visibility.Collapsed;
    tabPayable.Visibility = CanLookTab("003") ? Visibility.Visible : Visibility.Collapsed;
    tabHasReceived.Visibility = CanLookTab("004") ? Visibility.Visible : Visibility.Collapsed;
    tabHasPayable.Visibility = CanLookTab("005") ? Visibility.Visible : Visibility.Collapsed;
    tabInvoice.Visibility = CanLookTab("006") ? Visibility.Visible : Visibility.Collapsed;
    tabProjects.Visibility = CanLookTab("007") ? Visibility.Visible : Visibility.Collapsed;

    // 应收/应付操作权限
    BtnRecCreate.Tag = PermissionBypassed || Session.CanCreate(_contractModuleCode + "002");
    BtnRecModify.Tag = PermissionBypassed || Session.CanModify(_contractModuleCode + "002");
    BtnRecDelete.Tag = PermissionBypassed || Session.CanDelete(_contractModuleCode + "002");
    BtnRecSave.Tag = true;
    BtnRecCancel.Tag = true;

    BtnPayCreate.Tag = PermissionBypassed || Session.CanCreate(_contractModuleCode + "003");
    BtnPayModify.Tag = PermissionBypassed || Session.CanModify(_contractModuleCode + "003");
    BtnPayDelete.Tag = PermissionBypassed || Session.CanDelete(_contractModuleCode + "003");
    BtnPaySave.Tag = true;
    BtnPayCancel.Tag = true;

    // 已收新增入口使用财务“实收款”权限
    BtnHasReceivedCreate.Tag = PermissionBypassed || Session.CanCreate("004002001");
    BtnHasReceivedCreate.Visibility =
        (BtnHasReceivedCreate.Tag is true) ? Visibility.Visible : Visibility.Collapsed;

    SetReceiveableToolbarState();
    SetPayableToolbarState();
}

private bool CanLookTab(string suffix)
    => PermissionBypassed || Session.HasPermission(_contractModuleCode + suffix);
```

- [ ] **Step 4: 增加应收/应付展示行类型与加载逻辑**

在类末尾加入：

```csharp
private sealed class ReceiveableRow
{
    public ContractReceiveable Source { get; init; } = new();
    public string Title => Source.Title ?? "";
    public string ProjectDisplay { get; init; } = "";
    public decimal? Amount => Source.Amount;
    public DateTime? BeginTime => Source.BeginTime;
    public DateTime? EndTime => Source.EndTime;
    public string ReceiveableTypeDisplay { get; init; } = "";
    public string Description => Source.Description ?? "";
}

private sealed class PayableRow
{
    public ContractPayable Source { get; init; } = new();
    public string Title => Source.Title ?? "";
    public string ProjectDisplay { get; init; } = "";
    public decimal? Amount => Source.Amount;
    public string AccountPayableTypeDisplay { get; init; } = "";
    public string AccountPayableWayDisplay { get; init; } = "";
    public string Description => Source.Description ?? "";
}
```

替换现有 `LoadReceiveable` / `LoadPayable`：

```csharp
private void LoadReceiveable()
{
    var list = ContractFinanceService.ListReceiveables(_contractId);
    var projects = LoadProjectDisplayMap();
    var types = _receiveableTypes.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

    gridReceiveable.ItemsSource = list.Select(r => new ReceiveableRow
    {
        Source = r,
        ProjectDisplay = r.ProjectId is int pid && projects.TryGetValue(pid, out var pn) ? pn : "",
        ReceiveableTypeDisplay = r.ReceiveableType is short t && types.TryGetValue(t, out var tn)
            ? tn : r.ReceiveableType?.ToString() ?? ""
    }).ToList();

    ClearReceiveableForm();
    SetReceiveableToolbarState();
}

private void LoadPayable()
{
    var list = ContractFinanceService.ListPayables(_contractId);
    var projects = LoadProjectDisplayMap();
    var types = _payableTypes.ToDictionary(d => d.DictionaryId, d => d.Name ?? "");

    gridPayable.ItemsSource = list.Select(p => new PayableRow
    {
        Source = p,
        ProjectDisplay = p.ProjectId is int pid && projects.TryGetValue(pid, out var pn) ? pn : "",
        AccountPayableTypeDisplay = p.AccountPayableType is short t && types.TryGetValue(t, out var tn)
            ? tn : p.AccountPayableType?.ToString() ?? "",
        AccountPayableWayDisplay = p.AccountPayableWay is short w && _receiveableTypes
            .Any(d => d.DictionaryId == w)
                ? _receiveableTypes.First(d => d.DictionaryId == w).Name ?? ""
                : p.AccountPayableWay?.ToString() ?? ""
    }).ToList();

    ClearPayableForm();
    SetPayableToolbarState();
}

private Dictionary<int, string> LoadProjectDisplayMap()
{
    using var db = new SageLightDbContext();
    return db.ProjBaseInfos
        .Where(p => p.ContractId == _contractId)
        .Select(p => new { p.ProjectId, p.ProjectNumber, p.Name })
        .ToList()
        .ToDictionary(
            p => p.ProjectId,
            p => string.IsNullOrWhiteSpace(p.ProjectNumber)
                ? p.Name ?? ""
                : $"{p.ProjectNumber} {p.Name}".Trim());
}
```

- [ ] **Step 5: 新增工具栏状态与表单启用方法**

```csharp
private void SetReceiveableToolbarState()
{
    BtnRecCreate.Visibility = BtnRecCreate.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnRecModify.Visibility = BtnRecModify.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnRecDelete.Visibility = BtnRecDelete.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnRecSave.Visibility = BtnRecSave.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnRecCancel.Visibility = BtnRecCancel.Tag is true ? Visibility.Visible : Visibility.Collapsed;

    bool hasRow = gridReceiveable.GetFocusedRow() is ReceiveableRow;
    BtnRecCreate.IsEnabled = !_recEditing;
    BtnRecModify.IsEnabled = !_recEditing && hasRow;
    BtnRecDelete.IsEnabled = !_recEditing && hasRow;
    BtnRecSave.IsEnabled = _recEditing;
    BtnRecCancel.IsEnabled = _recEditing;
}

private void SetPayableToolbarState()
{
    BtnPayCreate.Visibility = BtnPayCreate.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnPayModify.Visibility = BtnPayModify.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnPayDelete.Visibility = BtnPayDelete.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnPaySave.Visibility = BtnPaySave.Tag is true ? Visibility.Visible : Visibility.Collapsed;
    BtnPayCancel.Visibility = BtnPayCancel.Tag is true ? Visibility.Visible : Visibility.Collapsed;

    bool hasRow = gridPayable.GetFocusedRow() is PayableRow;
    BtnPayCreate.IsEnabled = !_payEditing;
    BtnPayModify.IsEnabled = !_payEditing && hasRow;
    BtnPayDelete.IsEnabled = !_payEditing && hasRow;
    BtnPaySave.IsEnabled = _payEditing;
    BtnPayCancel.IsEnabled = _payEditing;
}

private void SetReceiveableFormEnabled(bool enabled)
{
    TxtRecTitle.IsEnabled = enabled;
    TxtRecAmount.IsEnabled = enabled;
    TxtRecProjectName.IsEnabled = false;
    BtnRecSelectProject.IsEnabled = enabled;
    DatRecBegin.IsEnabled = enabled;
    DatRecEnd.IsEnabled = enabled;
    CmbRecType.IsEnabled = enabled;
    TxtRecDescription.IsEnabled = enabled;
}

private void SetPayableFormEnabled(bool enabled)
{
    TxtPayTitle.IsEnabled = enabled;
    TxtPayAmount.IsEnabled = enabled;
    TxtPayProjectName.IsEnabled = false;
    BtnPaySelectProject.IsEnabled = enabled;
    CmbPayType.IsEnabled = enabled;
    CmbPayWay.IsEnabled = enabled;
    TxtPayDescription.IsEnabled = enabled;
}
```

- [ ] **Step 6: 增加选中行事件与表单填充/清空**

```csharp
private void GridReceiveable_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
{
    if (!_recEditing && gridReceiveable.GetFocusedRow() is ReceiveableRow row)
        FillReceiveableForm(row.Source);
    SetReceiveableToolbarState();
}

private void GridPayable_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
{
    if (!_payEditing && gridPayable.GetFocusedRow() is PayableRow row)
        FillPayableForm(row.Source);
    SetPayableToolbarState();
}

private void FillReceiveableForm(ContractReceiveable source)
{
    _recProjectId = source.ProjectId;
    TxtRecTitle.Text = source.Title ?? "";
    TxtRecAmount.Text = source.Amount?.ToString("F2") ?? "";
    TxtRecProjectName.Text = ProjectNameOf(source.ProjectId);
    DatRecBegin.DateTime = source.BeginTime;
    DatRecEnd.DateTime = source.EndTime;
    CmbRecType.SelectedItem = _receiveableTypes.FirstOrDefault(d => d.DictionaryId == source.ReceiveableType);
    TxtRecDescription.Text = source.Description ?? "";
}

private void ClearReceiveableForm()
{
    _recProjectId = null;
    TxtRecTitle.Text = "";
    TxtRecAmount.Text = "";
    TxtRecProjectName.Text = "";
    DatRecBegin.DateTime = null;
    DatRecEnd.DateTime = null;
    CmbRecType.SelectedItem = null;
    TxtRecDescription.Text = "";
}

private void FillPayableForm(ContractPayable source)
{
    _payProjectId = source.ProjectId;
    TxtPayTitle.Text = source.Title ?? "";
    TxtPayAmount.Text = source.Amount?.ToString("F2") ?? "";
    TxtPayProjectName.Text = ProjectNameOf(source.ProjectId);
    CmbPayType.SelectedItem = _payableTypes.FirstOrDefault(d => d.DictionaryId == source.AccountPayableType);
    CmbPayWay.SelectedItem = _receiveableTypes.FirstOrDefault(d => d.DictionaryId == source.AccountPayableWay);
    TxtPayDescription.Text = source.Description ?? "";
}

private void ClearPayableForm()
{
    _payProjectId = null;
    TxtPayTitle.Text = "";
    TxtPayAmount.Text = "";
    TxtPayProjectName.Text = "";
    CmbPayType.SelectedItem = null;
    CmbPayWay.SelectedItem = null;
    TxtPayDescription.Text = "";
}

private string ProjectNameOf(int? projectId)
{
    if (projectId == null) return "";
    using var db = new SageLightDbContext();
    var p = db.ProjBaseInfos.Find(projectId.Value);
    if (p == null) return "";
    return string.IsNullOrWhiteSpace(p.ProjectNumber)
        ? p.Name ?? ""
        : $"{p.ProjectNumber} {p.Name}".Trim();
}

private void SetEditingFormsDisabled()
{
    SetReceiveableFormEnabled(false);
    SetPayableFormEnabled(false);
}
```

- [ ] **Step 7: 调用 `SetEditingFormsDisabled()`**

在构造函数末尾（`ToolbarCreate_Click` 之前）调用一次：

```csharp
SetEditingFormsDisabled();
```

---

### Task 4: 应收 CRUD 事件

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs`

- [ ] **Step 1: 增加项目选择与 CRUD 处理器**

```csharp
private void BtnRecSelectProject_Click(object sender, RoutedEventArgs e)
{
    var items = LoadProjectSelectionItems();
    var win = new SelectionWindow("选择项目", items, preselectedId: _recProjectId?.ToString());
    if (win.ShowDialog() == true && win.SelectedItem != null)
    {
        _recProjectId = int.Parse(win.SelectedItem.Id);
        TxtRecProjectName.Text = win.SelectedItem.Name;
    }
}

private List<SelectionItem> LoadProjectSelectionItems()
{
    using var db = new SageLightDbContext();
    return db.ProjBaseInfos
        .Where(p => p.ContractId == _contractId)
        .OrderBy(p => p.Name)
        .ToList()
        .Select(p => new SelectionItem(
            p.ProjectId.ToString(),
            string.IsNullOrWhiteSpace(p.ProjectNumber)
                ? p.Name ?? ""
                : $"{p.ProjectNumber} {p.Name}".Trim()))
        .ToList();
}

private void RecCreate_Click(object sender, RoutedEventArgs e)
{
    if (_contractId <= 0)
    {
        MessageBox.Show("请先保存基本信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    _recEditing = true;
    _recIsNew = true;
    _recEditId = 0;
    ClearReceiveableForm();
    SetReceiveableFormEnabled(true);
    SetReceiveableToolbarState();
}

private void RecModify_Click(object sender, RoutedEventArgs e)
{
    if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
    {
        MessageBox.Show("请先选择一条应收信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    _recEditing = true;
    _recIsNew = false;
    _recEditId = row.Source.ReceiveableId;
    FillReceiveableForm(row.Source);
    SetReceiveableFormEnabled(true);
    SetReceiveableToolbarState();
}

private void RecSave_Click(object sender, RoutedEventArgs e)
{
    decimal? amount = decimal.TryParse(TxtRecAmount.Text, out var parsed) ? parsed : null;
    var error = ContractFinanceService.ValidateReceiveable(TxtRecTitle.Text, amount, _recProjectId);
    if (error != null)
    {
        MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    try
    {
        var item = new ContractReceiveable
        {
            ReceiveableId = _recIsNew ? 0 : _recEditId,
            ContractId = _contractId,
            Title = TxtRecTitle.Text.Trim(),
            ProjectId = _recProjectId,
            Amount = amount,
            BeginTime = DatRecBegin.DateTime,
            EndTime = DatRecEnd.DateTime,
            ReceiveableType = (short?)(CmbRecType.SelectedItem as SysDictionary)?.DictionaryId,
            Description = TxtRecDescription.Text?.Trim()
        };
        ContractFinanceService.SaveReceiveable(item, Session.CurrentUser?.UserId ?? 0);

        _recEditing = false;
        SetReceiveableFormEnabled(false);
        LoadReceiveable();
        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    catch (Exception ex)
    {
        MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}

private void RecDelete_Click(object sender, RoutedEventArgs e)
{
    if (gridReceiveable.GetFocusedRow() is not ReceiveableRow row)
    {
        MessageBox.Show("请先选择一条应收信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    var confirm = MessageBox.Show($"确定要删除应收信息「{row.Title}」吗？",
        "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
    if (confirm != MessageBoxResult.Yes) return;

    var error = ContractFinanceService.DeleteReceiveable(row.Source.ReceiveableId);
    if (error != null)
    {
        MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    LoadReceiveable();
    MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
}

private void RecCancel_Click(object sender, RoutedEventArgs e)
{
    _recEditing = false;
    SetReceiveableFormEnabled(false);
    ClearReceiveableForm();
    SetReceiveableToolbarState();
}
```

- [ ] **Step 2: 编译（只构建主程序）**

```bash
dotnet build QQCPA/QQCPA.csproj -c Debug -v minimal
```

Expected: 编译通过（若 Task 5 尚未完成，`Pay*` 处理器缺失会报错，需继续 Task 5）。

---

### Task 5: 应付 CRUD 事件

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs`

- [ ] **Step 1: 增加应付处理器**

```csharp
private void BtnPaySelectProject_Click(object sender, RoutedEventArgs e)
{
    var items = LoadProjectSelectionItems();
    var win = new SelectionWindow("选择项目", items, preselectedId: _payProjectId?.ToString());
    if (win.ShowDialog() == true && win.SelectedItem != null)
    {
        _payProjectId = int.Parse(win.SelectedItem.Id);
        TxtPayProjectName.Text = win.SelectedItem.Name;
    }
}

private void PayCreate_Click(object sender, RoutedEventArgs e)
{
    if (_contractId <= 0)
    {
        MessageBox.Show("请先保存基本信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    _payEditing = true;
    _payIsNew = true;
    _payEditId = 0;
    ClearPayableForm();
    SetPayableFormEnabled(true);
    SetPayableToolbarState();
}

private void PayModify_Click(object sender, RoutedEventArgs e)
{
    if (gridPayable.GetFocusedRow() is not PayableRow row)
    {
        MessageBox.Show("请先选择一条应付信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    _payEditing = true;
    _payIsNew = false;
    _payEditId = row.Source.PayableId;
    FillPayableForm(row.Source);
    SetPayableFormEnabled(true);
    SetPayableToolbarState();
}

private void PaySave_Click(object sender, RoutedEventArgs e)
{
    decimal? amount = decimal.TryParse(TxtPayAmount.Text, out var parsed) ? parsed : null;
    var error = ContractFinanceService.ValidatePayable(TxtPayTitle.Text, amount);
    if (error != null)
    {
        MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    try
    {
        var item = new ContractPayable
        {
            PayableId = _payIsNew ? 0 : _payEditId,
            ContractId = _contractId,
            Title = TxtPayTitle.Text.Trim(),
            ProjectId = _payProjectId,
            Amount = amount,
            AccountPayableType = (short?)(CmbPayType.SelectedItem as SysDictionary)?.DictionaryId,
            AccountPayableWay = (short?)(CmbPayWay.SelectedItem as SysDictionary)?.DictionaryId,
            Description = TxtPayDescription.Text?.Trim()
        };
        ContractFinanceService.SavePayable(item, Session.CurrentUser?.UserId ?? 0);

        _payEditing = false;
        SetPayableFormEnabled(false);
        LoadPayable();
        MessageBox.Show("保存成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
    }
    catch (Exception ex)
    {
        MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}

private void PayDelete_Click(object sender, RoutedEventArgs e)
{
    if (gridPayable.GetFocusedRow() is not PayableRow row)
    {
        MessageBox.Show("请先选择一条应付信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    var confirm = MessageBox.Show($"确定要删除应付信息「{row.Title}」吗？",
        "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question);
    if (confirm != MessageBoxResult.Yes) return;

    var error = ContractFinanceService.DeletePayable(row.Source.PayableId);
    if (error != null)
    {
        MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    LoadPayable();
    MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
}

private void PayCancel_Click(object sender, RoutedEventArgs e)
{
    _payEditing = false;
    SetPayableFormEnabled(false);
    ClearPayableForm();
    SetPayableToolbarState();
}
```

- [ ] **Step 2: 编译主程序**

```bash
dotnet build QQCPA/QQCPA.csproj -c Debug -v minimal
```

Expected: 编译通过。

---

### Task 6: Tab 切换/关闭守卫与已收新增入口

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs`

- [ ] **Step 1: 替换 TabControl_SelectionChanged**

```csharp
private void TabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
{
    var target = e.AddedItems.Count > 0 ? e.AddedItems[0] as TabItem : null;

    if (!_suppressTabGuard && (_isEditing || _recEditing || _payEditing))
    {
        var result = MessageBox.Show("当前有未保存的修改，是否放弃？", "提示",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK)
        {
            _suppressTabGuard = true;
            if (_isEditing) tabBaseInfo.IsSelected = true;
            else if (_recEditing) tabReceiveable.IsSelected = true;
            else if (_payEditing) tabPayable.IsSelected = true;
            _suppressTabGuard = false;
            return;
        }

        if (_isEditing) ToolbarCancel_Click(sender, e);
        if (_recEditing) RecCancel_Click(sender, e);
        if (_payEditing) PayCancel_Click(sender, e);
    }

    if (_contractId <= 0 || target == null) return;
    if (target == tabReceiveable) LoadReceiveable();
    else if (target == tabPayable) LoadPayable();
    else if (target == tabHasReceived) LoadHasReceived();
    else if (target == tabHasPayable) LoadHasPayable();
    else if (target == tabInvoice) LoadInvoice();
    else if (target == tabProjects) LoadProjects();
}
```

- [ ] **Step 2: 增加关闭守卫和已收新增**

```csharp
protected override void OnClosing(CancelEventArgs e)
{
    if (_isEditing || _recEditing || _payEditing)
    {
        var result = MessageBox.Show("当前有未保存的修改，确定关闭吗？", "提示",
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }
    }

    base.OnClosing(e);
}

private void BtnHasReceivedCreate_Click(object sender, RoutedEventArgs e)
{
    if (_contractId <= 0)
    {
        MessageBox.Show("请先保存基本信息", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    var window = new RealCollectionInfoWindow(moduleCode: "004002", contractId: _contractId)
    {
        Owner = this
    };
    if (window.ShowDialog() == true)
        LoadHasReceived();
}
```

- [ ] **Step 3: 编译主程序**

```bash
dotnet build QQCPA/QQCPA.csproj -c Debug -v minimal
```

Expected: 编译失败，提示 `RealCollectionInfoWindow` 没有 `contractId` 参数。继续下一个 Task。

---

### Task 7: 实收窗口支持合同过滤

**Files:**
- Modify: `QQCPA/Views/FinanceManagement/RealCollectionInfoWindow.xaml.cs`
- Modify: `QQCPA/Views/FinanceManagement/HasReceivedSplitWindow.xaml.cs`

- [ ] **Step 1: RealCollectionInfoWindow 增加 contractId**

字段区加入：

```csharp
private readonly int? _contractId;
```

构造函数改为：

```csharp
public RealCollectionInfoWindow(FinaRealCollection? item = null, string moduleCode = "", int? contractId = null)
```

在构造函数内赋值：

```csharp
_contractId = contractId;
```

`InsertDetail_Click` 中的拆分窗口调用改为：

```csharp
var window = new HasReceivedSplitWindow(totalAmount, _pendingDetails, _realCollectionId, _contractId) { Owner = this };
```

- [ ] **Step 2: HasReceivedSplitWindow 增加合同过滤**

字段区加入：

```csharp
private readonly int? _contractId;
```

构造函数改为：

```csharp
public HasReceivedSplitWindow(decimal total, List<FinaHasReceived>? existing = null,
    int realCollectionId = 0, int? contractId = null)
```

在 `_realCollectionId = realCollectionId;` 之后加入：

```csharp
_contractId = contractId;
```

`LoadComboBoxData` 改为：

```csharp
private void LoadComboBoxData()
{
    _projectOptions = RealCollectionSplitService.GetProjectOptions(_db);
    if (_contractId is int cid && cid > 0)
        _projectOptions = _projectOptions.Where(p => p.ContractId == cid).ToList();

    CmbProject.ItemsSource = _projectOptions;
}
```

- [ ] **Step 3: 编译主程序**

```bash
dotnet build QQCPA/QQCPA.csproj -c Debug -v minimal
```

Expected: 编译通过。

---

### Task 8: 基本信息保存保持窗口打开 + 合同删除完整性

**Files:**
- Modify: `QQCPA/Views/CustomerManagement/ContractWindow.xaml.cs`
- Modify: `QQCPA/Views/CustomerManagement/ContractListPage.xaml.cs`
- Modify: `QQCPA/Views/CustomerManagement/CustomerWindow.xaml.cs`

- [ ] **Step 1: 修改工具栏状态判断**

`SetToolbarState` 中把：

```csharp
BtnToolbarModify.IsEnabled = !_isEditing && _editItem != null;
BtnToolbarDelete.IsEnabled = !_isEditing && _editItem != null;
```

改为：

```csharp
BtnToolbarModify.IsEnabled = !_isEditing && _contractId > 0;
BtnToolbarDelete.IsEnabled = !_isEditing && _contractId > 0;
```

- [ ] **Step 2: 修改 Modify/Cancel/Save/Delete**

`ToolbarModify_Click` 改为：

```csharp
private void ToolbarModify_Click(object sender, RoutedEventArgs e)
{
    if (_contractId <= 0) return;
    SetFormEnabled(true);
    _isEditing = true;
    SetToolbarState();
}
```

`ToolbarCancel_Click` 改为：

```csharp
private void ToolbarCancel_Click(object sender, RoutedEventArgs e)
{
    _isEditing = false;
    SetFormEnabled(false);

    var current = _contractId > 0 ? _db.ContractBaseInfos.Find(_contractId) : null;
    if (current != null)
        FillFormFields(current);
    else
        ClearFormFields();

    SetToolbarState();
}
```

`ToolbarSave_Click` 改为：

```csharp
private void ToolbarSave_Click(object sender, RoutedEventArgs e)
{
    if (string.IsNullOrWhiteSpace(_selectedInstitutionIds))
    {
        MessageBox.Show("请选择机构", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    try
    {
        if (_contractId > 0)
        {
            var c = _db.ContractBaseInfos.Find(_contractId);
            if (c != null)
            {
                ApplyFormToEntity(c);
                _db.SaveChanges();
            }
        }
        else
        {
            var newContract = new ContractBaseInfo
            {
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };
            ApplyFormToEntity(newContract);
            _db.ContractBaseInfos.Add(newContract);
            _db.SaveChanges();
            _contractId = newContract.ContractId;
            filePanel.Bind(newContract.ContractId, "/Customer/Contract");
            EnableDataTabs(true);
        }

        _isEditing = false;
        _hasSavedChanges = true;
        SetFormEnabled(false);
        SetToolbarState();

        MessageBox.Show("保存成功，可继续录入应收/应付/已收", "提示",
            MessageBoxButton.OK, MessageBoxImage.Information);
    }
    catch (Exception ex)
    {
        MessageBox.Show($"保存失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
```

`ToolbarDelete_Click` 改为：

```csharp
private void ToolbarDelete_Click(object sender, RoutedEventArgs e)
{
    if (_contractId <= 0) return;

    var contract = _db.ContractBaseInfos.Find(_contractId);
    if (contract == null) return;

    if (_db.ProjBaseInfos.Any(p => p.ContractId == _contractId))
    {
        MessageBox.Show("合同下存在关联项目，不能删除", "提示",
            MessageBoxButton.OK, MessageBoxImage.Warning);
        return;
    }

    var result = MessageBox.Show($"确定要删除合同「{contract.Name}」吗？",
        "确认删除", MessageBoxButton.OKCancel, MessageBoxImage.Question);
    if (result != MessageBoxResult.OK) return;

    try
    {
        var receiveables = _db.ContractReceiveables.Where(r => r.ContractId == _contractId).ToList();
        var payables = _db.ContractPayables.Where(p => p.ContractId == _contractId).ToList();
        _db.ContractReceiveables.RemoveRange(receiveables);
        _db.ContractPayables.RemoveRange(payables);
        _db.ContractBaseInfos.Remove(contract);
        _db.SaveChanges();

        _hasSavedChanges = true;
        MessageBox.Show("删除成功", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
        DialogResult = true;
        Close();
    }
    catch (Exception ex)
    {
        MessageBox.Show($"删除失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}
```

- [ ] **Step 3: 更新列表调用方刷新条件**

在 `ContractListPage.xaml.cs` 中，把所有：

```csharp
if (window.ShowDialog() == true)
    ReloadData();
```

改为：

```csharp
window.ShowDialog();
if (window.HasSavedChanges)
    ReloadData();
```

共 4 处（`BtnAdd_Click`、`BtnEdit_Click`、`BtnDelete?` 打开处、行激活处）。逐处确认变量名都是 `window`。

在 `CustomerWindow.xaml.cs` 中，把 3 处：

```csharp
if (window.ShowDialog() == true)
    LoadContracts();
```

改为：

```csharp
window.ShowDialog();
if (window.HasSavedChanges)
    LoadContracts();
```

- [ ] **Step 4: 编译主程序**

```bash
dotnet build QQCPA/QQCPA.csproj -c Debug -v minimal
```

Expected: 编译通过。

---

### Task 9: 验证

**Files:**
- No changes.

- [ ] **Step 1: 构建测试项目**

```bash
dotnet build QQCPA.UITests/QQCPA.UITests.csproj -c Debug -v minimal
```

Expected: 构建成功。

- [ ] **Step 2: 运行新增服务测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~ContractFinanceServiceTests" -v minimal --no-build
```

Expected: 5/5 通过。

- [ ] **Step 3: 运行合同相关测试**

```bash
dotnet test QQCPA.UITests/QQCPA.UITests.csproj --filter "FullyQualifiedName~Contract" -v minimal --no-build
```

Expected: 全部通过。若出现既有失败，记录失败用例并在汇报中说明是否与本改动相关。

- [ ] **Step 4: 手动验证（用户执行）**

使用 `liujw/961217` 登录，打开合同：
1. 修改已有合同，切到应收信息：新增/修改/删除/保存各一次。
2. 应付信息同样操作。
3. 已收信息点“新增已收”，确认项目下拉只显示当前合同项目，保存后合同窗口列表刷新。
4. 检查工具栏与 Tab 内按钮图标正常显示。
5. 新建合同：保存基本信息后窗口不关闭，可直接继续录入应收。

---

## Self-Review

- Spec coverage：
  - 权限模型 → Task 3（Tab 可见性 + 按钮权限 + 固定 `002002`）。
  - 应收/应付 UI 与 CRUD → Task 2/3/4/5。
  - 已收复刻 → Task 2（入口）+ Task 6（打开窗口）+ Task 7（合同过滤）。
  - 新建合同保持打开 → Task 8。
  - 合同删除完整性 → Task 8。
  - SVG 图标 → Task 2/3。
  - 测试 → Task 1/9。
- 占位符扫描：未发现 TBD/TODO。
- 类型一致性：服务方法签名在 Task 1 定义，Task 4/5 按同一签名调用；控件名在 Task 2 定义，Task 3–6 使用一致。
