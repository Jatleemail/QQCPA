using System.Collections.Generic;
using System.ComponentModel;
using QQCPA.Controls;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 文件夹气泡（<c>MessageType=2</c>）视图模型层的直测。
///
/// 背景：气泡的**视觉**渲染无法在本机无头验证——DataTemplate 的内容只在真实可视化树里才实例化，
/// 而本机无法注入合成输入（见 MEMORY：QQCPA UI 自动化验证）。Task 8 的教训是「能编译」不足以作为
/// UI 交付物的证据，故本用例退到视图模型层，把本任务真正可判定的逻辑钉住：
/// 1) <see cref="ChatMessageVm.From"/> 对文件夹行的映射（IsFolder / FileCount / FolderSummaryText）；
/// 2) 展开态的 INPC 通知——这是展开**真正生效**的机制（ScrollViewer 的 Visibility 绑定它），
///    只断言 FolderToggleText 变了而不断言通知，等于假设它可以工作；
/// 3) 同值重复赋值不重复通知（setter 提前返回）；
/// 4) <c>MessageType=1</c> 历史文件消息的向后兼容路径不得回归；
/// 5) 清单行的尺寸文本确实走 <see cref="QQCPA.Helpers.SizeText.Format"/>。
///
/// 纯视图模型用例：不碰 WPF、不占 STA 线程、不连库（ProjChatMessage 在内存里构造）。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatFolderBubbleVmTests
{
    private const long FolderTotalBytes = 24189132;
    private const int FolderFileCount = 694;

    /// <summary>构造一条 MessageType=2 的文件夹行：FilePath 存放文件夹相对路径。</summary>
    private static ProjChatMessage FolderRow() => new()
    {
        MessageId = 9001,
        SenderId = 42,
        SenderName = "liujw",
        MessageType = 2,
        MessageContent = null,
        FileName = "AnimeProductionStudio",
        FilePath = "AnimeProductionStudio",
        FileSize = FolderTotalBytes,
        FileCount = FolderFileCount
    };

    [Fact(DisplayName = "TC-CHATFOLDER-06 类型3系统项目文件夹通知：映射为项目文件夹，不是聊天文件夹")]
    public void From_ProjectFolderNotification_MapsType3()
    {
        var vm = ChatMessageVm.From(new ProjChatMessage
        {
            MessageId = 9002,
            SenderId = null,
            SenderName = "系统",
            MessageType = 3,
            MessageContent = "已创建主报告文件夹，群组成员可上传。",
            FileName = "报告信息 # 1",
            FilePath = "历史文件/报告信息 # 1",
            FileSize = 0,
            FileCount = 0
        }, 42);

        Assert.True(vm.IsProjectFolder);
        Assert.False(vm.IsFolder);
        Assert.False(vm.IsMine);
        Assert.Equal("系统", vm.SenderName);
        Assert.Equal("已创建主报告文件夹，群组成员可上传。", vm.Content);
        Assert.Equal("报告信息 # 1", vm.FileName);
        Assert.Equal("历史文件/报告信息 # 1", vm.FileRelativePath);
    }

    [Fact(DisplayName = "TC-CHATFOLDER-01 From 映射文件夹行：IsFolder / MessageType / FileCount / 副标题")]
    public void From_FolderRow_MapsFolderFields()
    {
        var vm = ChatMessageVm.From(FolderRow(), 42);

        Assert.True(vm.IsFolder);
        Assert.Equal(2, vm.MessageType);
        Assert.Equal(FolderFileCount, vm.FileCount);
        Assert.Equal("AnimeProductionStudio", vm.FileName);
        Assert.Equal("AnimeProductionStudio", vm.FileRelativePath);

        // 期望串由 SizeText.Format 推导而非硬编码 23.1 MB：格式化实现若变更，这里要**响亮地**失败。
        var expected = $"{FolderFileCount} 个文件 · {SizeText.Format(FolderTotalBytes)}";
        Assert.Equal(expected, vm.FolderSummaryText);
        Assert.Contains("23.1 MB", vm.FolderSummaryText);   // 顺带钉住本次的取值，防止两边同时改坏
    }

    [Fact(DisplayName = "TC-CHATFOLDER-02 展开态：默认折叠 + 切换文案 + 两个属性的 INPC 通知")]
    public void IsFolderExpanded_DefaultAndToggle_RaisesInpc()
    {
        var vm = ChatMessageVm.From(FolderRow(), 42);
        var raised = new List<string>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName ?? "");

        Assert.False(vm.IsFolderExpanded);
        Assert.Equal("查看文件", vm.FolderToggleText);

        vm.IsFolderExpanded = true;

        Assert.True(vm.IsFolderExpanded);
        Assert.Equal("收起文件", vm.FolderToggleText);
        // 展开真正生效靠的是通知：没有这两条，绑定不会重算，界面按了没反应。
        Assert.Contains(nameof(ChatMessageVm.IsFolderExpanded), raised);
        Assert.Contains(nameof(ChatMessageVm.FolderToggleText), raised);

        raised.Clear();
        vm.IsFolderExpanded = false;

        Assert.False(vm.IsFolderExpanded);
        Assert.Equal("查看文件", vm.FolderToggleText);
        Assert.Contains(nameof(ChatMessageVm.IsFolderExpanded), raised);
        Assert.Contains(nameof(ChatMessageVm.FolderToggleText), raised);
    }

    [Fact(DisplayName = "TC-CHATFOLDER-03 同值重复赋值不重复通知（setter 提前返回）")]
    public void IsFolderExpanded_SameValueTwice_DoesNotReRaise()
    {
        var vm = ChatMessageVm.From(FolderRow(), 42);
        var raised = new List<string>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName ?? "");

        vm.IsFolderExpanded = true;
        var afterFirst = raised.Count;
        Assert.True(afterFirst > 0);

        raised.Clear();
        vm.IsFolderExpanded = true;   // 同值
        Assert.Empty(raised);

        raised.Clear();
        vm.IsFolderExpanded = false;  // 变值 → 必须通知
        Assert.NotEmpty(raised);

        raised.Clear();
        vm.IsFolderExpanded = false;  // 同值
        Assert.Empty(raised);
    }

    [Fact(DisplayName = "TC-CHATFOLDER-04 向后兼容：MessageType=1 仍是文件气泡且尺寸文本正确")]
    public void From_LegacyFileRow_StaysFileBubble()
    {
        var row = new ProjChatMessage
        {
            MessageId = 9002,
            SenderId = 42,
            SenderName = "liujw",
            MessageType = 1,
            FileName = "report.xlsx",
            FilePath = "docs/report.xlsx",
            FileSize = 5242880,
            FileCount = null
        };

        var vm = ChatMessageVm.From(row, 42);

        Assert.False(vm.IsFolder);
        Assert.Equal(1, vm.MessageType);
        Assert.Null(vm.FileCount);
        Assert.Equal(SizeText.Format(5242880), vm.FileSizeText);
        Assert.Equal("5.0 MB", vm.FileSizeText);
        Assert.Equal("0 个文件 · 5.0 MB", vm.FolderSummaryText);   // 未展开的文件夹气泡不参与渲染
    }

    [Fact(DisplayName = "TC-CHATFOLDER-05 文本消息（MessageType=0）不落入文件夹分支")]
    public void From_TextRow_IsNotFolder()
    {
        var vm = ChatMessageVm.From(new ProjChatMessage
        {
            MessageId = 9003,
            SenderId = 7,
            SenderName = "zhangsan",
            MessageType = 0,
            MessageContent = "hello"
        }, 42);

        Assert.False(vm.IsFolder);
        Assert.False(vm.IsMine);
        Assert.Equal("", vm.FileSizeText);
        Assert.Empty(vm.FolderFiles);
    }

    [Fact(DisplayName = "TC-CHATFOLDER-06 ChatFileItemVm.SizeText 经 SizeText.Format 格式化 long")]
    public void ChatFileItemVm_SizeText_FormatsThroughHelper()
    {
        Assert.Equal(SizeText.Format(24189132), new ChatFileItemVm { RelativePath = "a/b.mp4", Size = 24189132 }.SizeText);
        Assert.Equal("23.1 MB", new ChatFileItemVm { Size = 24189132 }.SizeText);
        Assert.Equal("0 B", new ChatFileItemVm { Size = 0 }.SizeText);        // 截断/占位行用的 0
        Assert.Equal("512 B", new ChatFileItemVm { Size = 512 }.SizeText);
        Assert.Equal(SizeText.Format(2048), new ChatFileItemVm { Size = 2048 }.SizeText);
    }

    [Fact(DisplayName = "TC-CHATFOLDER-07 FolderFiles 默认空集合，可增行且保持插入顺序")]
    public void FolderFiles_StartsEmpty_AndCollectsItems()
    {
        var vm = ChatMessageVm.From(FolderRow(), 42);
        Assert.Empty(vm.FolderFiles);

        vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = "AnimeProductionStudio/a.mp4", Size = 1024 });
        vm.FolderFiles.Add(new ChatFileItemVm { RelativePath = "（仅显示前 5 万个文件）", Size = 0 });

        Assert.Equal(2, vm.FolderFiles.Count);
        Assert.Equal("AnimeProductionStudio/a.mp4", vm.FolderFiles[0].RelativePath);
        Assert.Equal("（仅显示前 5 万个文件）", vm.FolderFiles[1].RelativePath);
    }
}
