using System;
using System.Linq;
using System.Windows;
using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.FinanceManagement;

namespace QQCPA.Controls.Finance;

public partial class HasReceivedTabControl : ContractFinanceTabBase
{
    public HasReceivedTabControl()
    {
        InitializeComponent();
        btnCreate.Glyph = new DXImageExtension("svgimages/xaf/action_new.svg")
            .ProvideValue(null) as System.Windows.Media.ImageSource;
        btnCreate.GlyphWidth = 16;
        btnCreate.GlyphHeight = 16;
        ApplyPermission();
    }

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridHasReceived.ItemsSource = null;
            return;
        }

        using var db = new SageLightDbContext();
        gridHasReceived.ItemsSource = db.FinaHasReceiveds
            .Where(h => h.ContractId == ContractId)
            .OrderByDescending(h => h.PaymentsReceivedDate)
            .ToList();
    }

    protected override void ApplyReadOnly(bool readOnly)
    {
        if (!IsInitialized) return;
        ToolbarBorder.Visibility = readOnly ? Visibility.Collapsed : Visibility.Visible;
        ApplyPermission();
    }

    private void ApplyPermission()
    {
        var canCreate = PermissionBypassed || Session.CanCreate("004002001");
        btnCreate.Visibility = canCreate ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnCreate_Click(object sender, RoutedEventArgs e)
    {
        if (ContractId <= 0)
        {
            MessageBox.Show("请先保存项目/合同", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new RealCollectionInfoWindow(
            moduleCode: "004002", contractId: ContractId)
        {
            Owner = Window.GetWindow(this)
        };
        if (window.ShowDialog() == true)
            Load();
    }

    /// <summary>
    /// 双击已收行：打开所属实收单（含拆分明细）查看详情；
    /// 未关联实收单的历史记录（直接从已收维护页录入）回退打开单条编辑窗。
    /// </summary>
    private void Grid_RowDoubleClick(
        object sender, DevExpress.Xpf.Grid.RowDoubleClickEventArgs e)
    {
        if (gridHasReceived.GetFocusedRow() is not FinaHasReceived row) return;

        if (row.RealCollectionId is int realId && realId > 0)
        {
            using var db = new SageLightDbContext();
            var real = db.FinaRealCollections.AsNoTracking()
                .FirstOrDefault(r => r.RealCollectionId == realId);
            if (real != null)
            {
                var window = new RealCollectionInfoWindow(real)
                {
                    Owner = Window.GetWindow(this)
                };
                if (window.ShowDialog() == true) Load();
                return;
            }
        }

        var fallback = new HasReceivedWindow(row) { Owner = Window.GetWindow(this) };
        if (fallback.ShowDialog() == true) Load();
    }
}
