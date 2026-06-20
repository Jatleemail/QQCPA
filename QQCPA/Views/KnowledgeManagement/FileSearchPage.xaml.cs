using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

public partial class FileSearchPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public FileSearchPage()
    {
        InitializeComponent();
        LoadData(_db.FileManagements.OrderByDescending(f => f.CreateTime).ToList());
    }

    /// <summary>将文件实体投影为展示行（join Sys_User 取上传人姓名）。</summary>
    private void LoadData(List<FileManagement> files)
    {
        var userIds = files.Select(f => f.CreateUserId).Distinct().ToList();
        var userMap = _db.SysUsers
            .Where(u => userIds.Contains(u.UserId))
            .ToDictionary(u => u.UserId, u => u.Name);

        gridControl.ItemsSource = files.Select(f => new FileListRow
        {
            FileId = f.FileId,
            Name = f.Name,
            FileType = f.FileType,
            FileSize = f.FileSize,
            FileSizeText = FileListRow.FormatSize(f.FileSize),
            CreateTime = f.CreateTime,
            UploaderName = userMap.TryGetValue(f.CreateUserId, out var n) ? n : f.CreateUserId.ToString(),
            Path = f.Path,
            Keyword = f.Keyword
        }).ToList();
    }

    private void BtnSearch_ItemClick(object sender, ItemClickEventArgs e)
    {
        var query = _db.FileManagements.AsQueryable();

        if (!string.IsNullOrWhiteSpace(TxtFileName.Text))
            query = query.Where(f => f.Name != null && f.Name.Contains(TxtFileName.Text));

        // 上传人按姓名模糊匹配（先在 Sys_User 中找匹配的 UserID）
        if (!string.IsNullOrWhiteSpace(TxtUploader.Text))
        {
            var keyword = TxtUploader.Text.Trim();
            var matchedIds = _db.SysUsers
                .Where(u => u.Name != null && u.Name.Contains(keyword))
                .Select(u => u.UserId)
                .ToList();
            query = query.Where(f => matchedIds.Contains(f.CreateUserId));
        }

        if (!string.IsNullOrWhiteSpace(TxtFileType.Text))
            query = query.Where(f => f.FileType != null && f.FileType.Contains(TxtFileType.Text));

        if (DtFrom.DateTime != DateTime.MinValue)
            query = query.Where(f => f.CreateTime >= DtFrom.DateTime);

        if (DtTo.DateTime != DateTime.MinValue)
            query = query.Where(f => f.CreateTime <= DtTo.DateTime.AddDays(1));

        LoadData(query.OrderByDescending(f => f.CreateTime).ToList());
    }

    private void BtnClear_ItemClick(object sender, ItemClickEventArgs e)
    {
        TxtFileName.Text = "";
        TxtUploader.Text = "";
        TxtFileType.Text = "";
        DtFrom.EditValue = null;
        DtTo.EditValue = null;
        LoadData(_db.FileManagements.OrderByDescending(f => f.CreateTime).ToList());
    }

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (gridControl.GetFocusedRow() is not FileListRow row) return;
        var win = new FileInformationWindow(row.FileId);
        win.ShowDialog();
        BtnSearch_ItemClick(sender, null!);
    }
}
