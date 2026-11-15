using DevExpress.Xpf.Bars;
using DevExpress.Xpf.Core;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace QQCPA.Helpers;

/// <summary>
/// 给 DevExpress 按钮统一挂内置 SVG 图标（DevExpress.Images，与菜单图标同源）：
/// <see cref="SimpleButton"/> 以及工具栏的 <see cref="BarButtonItem"/>（ToolBarControl/BarManager 里的按钮）。
///
/// 用法：进程启动时调用一次 <see cref="Register"/>（见 App 静态构造函数）。之后按钮在 Loaded 时
/// 按 Content 文案自动匹配动作图标，新增页面/按钮无需再逐个写 Glyph。
/// 已经显式设置 Glyph 的按钮（如各窗口的 ApplyToolbarIcons、列表页带 Glyph 的 BarButtonItem）
/// 保持原样，不会被覆盖。
///
/// 纯符号按钮（+、...、×）改为图标按钮：图标代替符号显示，原符号转成自动化名称，
/// 便于 UIA 自动化与读屏软件识别。
/// </summary>
public static class ButtonIconHelper
{
    private const int DefaultGlyphSize = 16;
    private const int MinGlyphSize = 12;

    /// <summary>SimpleButton 自身（边框、内边距）在图标之外的固定占位（按 13px 字号实测）。</summary>
    private const double ButtonChromeWidth = 22;

    /// <summary>图标与文字的默认间距（DevExpress 主题默认值）。</summary>
    private const double GlyphContentGap = 5;

    // 动作图标（全部来自 DevExpress.Images 的 svgimages 资源，路径均已实测可加载）
    private const string NewIcon = "svgimages/xaf/action_new.svg";
    private const string EditIcon = "svgimages/xaf/action_edit.svg";
    private const string DeleteIcon = "svgimages/xaf/action_delete.svg";
    private const string SaveIcon = "svgimages/xaf/action_save.svg";
    private const string CancelIcon = "svgimages/xaf/action_cancel.svg";
    private const string OkIcon = "svgimages/icon builder/actions_check.svg";
    private const string SearchIcon = "svgimages/xaf/action_search.svg";
    private const string RefreshIcon = "svgimages/xaf/action_refresh.svg";
    private const string ClearIcon = "svgimages/icon builder/actions_removecircled.svg";
    private const string ResetIcon = "svgimages/outlook inspired/reset.svg";
    private const string CloseIcon = "svgimages/xaf/action_close.svg";
    private const string ExitIcon = "svgimages/xaf/action_exit.svg";
    private const string UploadIcon = "svgimages/arrows/moveup.svg";
    private const string DownloadIcon = "svgimages/arrows/movedown.svg";
    private const string ExportIcon = "svgimages/export/exportfile.svg";
    private const string ImportIcon = "svgimages/scheduling/import.svg";
    private const string PrintIcon = "svgimages/xaf/action_printing_print.svg";
    private const string PrevIcon = "svgimages/arrows/prev.svg";
    private const string NextIcon = "svgimages/arrows/next.svg";
    private const string FlowIcon = "svgimages/navigation/forward.svg";
    private const string StartIcon = "svgimages/xaf/action_workflow_activate.svg";
    private const string FolderIcon = "svgimages/icon builder/actions_folderopen.svg";
    private const string ReplyIcon = "svgimages/outlook inspired/arrowturnleft.svg";
    private const string SendIcon = "svgimages/icon builder/actions_send.svg";
    private const string MailIcon = "svgimages/outlook inspired/glyph_mail.svg";
    private const string HistoryIcon = "svgimages/icon builder/actions_list.svg";
    private const string ViewIcon = "svgimages/xaf/action_open_object.svg";
    private const string CalendarIcon = "svgimages/icon builder/actions_calendar.svg";

    /// <summary>
    /// 文案关键词 → 图标。按关键词长度倒序匹配，保证「修改历史」优先于「修改」、
    /// 「确认导入」优先于「确认」这类长文案不会被短规则抢走。
    /// </summary>
    private static readonly (string Keyword, string IconPath)[] Rules = new (string Keyword, string IconPath)[]
    {
        ("修改历史", HistoryIcon),
        ("确认导入", ImportIcon),
        ("标记已读", MailIcon),
        ("查看详情", ViewIcon),
        ("写日报", NewIcon),
        ("周视图", CalendarIcon),
        ("月视图", CalendarIcon),
        ("新增", NewIcon),
        ("新建", NewIcon),
        ("添加", NewIcon),
        ("修改", EditIcon),
        ("编辑", EditIcon),
        ("删除", DeleteIcon),
        ("保存", SaveIcon),
        ("取消", CancelIcon),
        ("确定", OkIcon),
        ("确认", OkIcon),
        ("搜索", SearchIcon),
        ("查询", SearchIcon),
        ("刷新", RefreshIcon),
        ("清空", ClearIcon),
        ("清除", ClearIcon),
        ("重置", ResetIcon),
        ("关闭", CloseIcon),
        ("退出", ExitIcon),
        ("上传", UploadIcon),
        ("下载", DownloadIcon),
        ("导出", ExportIcon),
        ("导入", ImportIcon),
        ("打印", PrintIcon),
        ("上一步", PrevIcon),
        ("下一步", NextIcon),
        ("退回", PrevIcon),
        ("返回", PrevIcon),
        ("流转", FlowIcon),
        ("启动", StartIcon),
        ("打开", FolderIcon),
        ("回复", ReplyIcon),
        ("发送", SendIcon),
    }.OrderByDescending(r => r.Keyword.Length).ToArray();

    /// <summary>纯符号按钮：符号 → 图标 + 自动化名称。</summary>
    private static readonly Dictionary<string, (string IconPath, string AutomationName)> SymbolButtons = new()
    {
        ["+"] = (SearchIcon, "选择"),
        ["..."] = (ViewIcon, "查看"),
        ["×"] = (ClearIcon, "清除"),
    };

    private static int _registered;
    private static readonly Dictionary<string, ImageSource> IconCache = new();
    private static readonly object IconCacheLock = new();

    /// <summary>按工具栏缓存「是否有富余宽度加宽按钮」，同一排按钮保持一致的取舍。</summary>
    private static readonly ConditionalWeakTable<StackPanel, StrongBox<bool>> PanelCanGrow = new();

    /// <summary>
    /// 全局注册一次：按钮加载时自动套用图标。重复调用无副作用。
    /// </summary>
    public static void Register()
    {
        if (Interlocked.Exchange(ref _registered, 1) != 0) return;

        EventManager.RegisterClassHandler(
            typeof(SimpleButton),
            FrameworkElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => Apply((SimpleButton)sender)));

        // BarButtonItem 是 FrameworkContentElement，ToolBarControl/BarManager 里同样会触发 Loaded。
        EventManager.RegisterClassHandler(
            typeof(BarButtonItem),
            FrameworkContentElement.LoadedEvent,
            new RoutedEventHandler((sender, _) => Apply((BarButtonItem)sender)));
    }

    /// <summary>
    /// 给单个按钮套用图标。已有 Glyph 或 Content 不是可识别的文案时不做任何修改。
    /// </summary>
    public static void Apply(SimpleButton button)
    {
        if (button == null || button.Glyph != null) return;
        if (button.Content is not string rawContent) return;

        var text = rawContent.Trim();
        if (text.Length == 0) return;

        if (SymbolButtons.TryGetValue(text, out var symbol))
        {
            // 符号按钮改成纯图标按钮：符号先清掉，图标按整钮区域放。
            // 注意必须置 null 而不是空串：空串仍会参与内容排版，22px 的小按钮会把图标挤没。
            button.Content = null;
            button.Glyph = LoadIcon(symbol.IconPath);
            button.GlyphWidth = DefaultGlyphSize;
            button.GlyphHeight = DefaultGlyphSize;

            if (string.IsNullOrEmpty(AutomationProperties.GetName(button)))
                AutomationProperties.SetName(button, symbol.AutomationName);
            return;
        }

        if (TryResolveByKeyword(text, out var iconPath))
            SetGlyph(button, text, iconPath);
    }

    /// <summary>
    /// 给工具栏按钮套用图标。已有 Glyph 或 Content 不可识别时不做任何修改。
    /// </summary>
    public static void Apply(BarButtonItem item)
    {
        if (item == null || item.Glyph != null) return;
        if (item.Content is not string rawContent) return;

        var text = rawContent.Trim();
        if (text.Length == 0 || !TryResolveByKeyword(text, out var iconPath)) return;

        item.Glyph = LoadIcon(iconPath);
        if (item.GlyphSize == GlyphSize.Default)
            item.GlyphSize = GlyphSize.Small;
        if (item.BarItemDisplayMode == BarItemDisplayMode.Default)
            item.BarItemDisplayMode = BarItemDisplayMode.ContentAndGlyph;
    }

    private static bool TryResolveByKeyword(string text, out string iconPath)
    {
        foreach (var (keyword, path) in Rules)
        {
            if (text.IndexOf(keyword, StringComparison.Ordinal) < 0) continue;
            iconPath = path;
            return true;
        }

        iconPath = null;
        return false;
    }

    /// <summary>
    /// 套用图标。这些工具栏按钮大多写死了宽度：
    /// 1) 宽度够 → 直接 16px 图标；
    /// 2) 不够但所在工具栏还有富余 → 把按钮加宽到刚好放下「图标 + 文字」；
    /// 3) 工具栏也挤（如项目右侧文件面板）或按钮在 DataTemplate 里 → 优先缩到 12px，
    ///    再放不下就不加图标。任何情况下都不截断按钮文字。
    /// </summary>
    private static void SetGlyph(SimpleButton button, string text, string iconPath)
    {
        if (double.IsNaN(button.Width))
        {
            ApplyGlyph(button, iconPath, DefaultGlyphSize);
            return;
        }

        var textWidth = MeasureTextWidth(button, text);
        var neededWidth = textWidth + ButtonChromeWidth + GlyphContentGap + DefaultGlyphSize;

        if (button.Width >= neededWidth)
        {
            ApplyGlyph(button, iconPath, DefaultGlyphSize);
            return;
        }

        // DataTemplate 内的按钮宽度受单元格约束，不能加宽
        if (button.TemplatedParent == null && CanGrowParentPanel(button))
        {
            button.Width = Math.Ceiling(neededWidth);
            ApplyGlyph(button, iconPath, DefaultGlyphSize);
            return;
        }

        // 空间不足：图标缩到 12px（间距压到 0）再试一次
        var glyphSize = (int)Math.Floor(button.Width - textWidth - ButtonChromeWidth);
        if (glyphSize < MinGlyphSize) return;

        glyphSize = Math.Min(glyphSize, DefaultGlyphSize);
        button.GlyphToContentOffset = 0;
        ApplyGlyph(button, iconPath, glyphSize);
    }

    private static void ApplyGlyph(SimpleButton button, string iconPath, int glyphSize)
    {
        button.Glyph = LoadIcon(iconPath);
        button.GlyphWidth = glyphSize;
        button.GlyphHeight = glyphSize;
    }

    /// <summary>
    /// 判断按钮所在的横向工具栏是否还有足够宽度容纳「文字 + 图标」。
    /// 以整条工具栏为单位一次性判断并缓存，避免出现同一排按钮有的有图标、有的没有。
    /// </summary>
    private static bool CanGrowParentPanel(SimpleButton button)
    {
        if (button.Parent is not StackPanel panel || panel.Orientation != Orientation.Horizontal)
            return true;

        var cached = PanelCanGrow.GetValue(panel, p => new StrongBox<bool>(ComputePanelCanGrow(p)));
        return cached.Value;
    }

    private static bool ComputePanelCanGrow(StackPanel panel)
    {
        if ((panel.Parent as FrameworkElement ?? LogicalTreeHelper.GetParent(panel) as FrameworkElement) is not { } host)
            return false;

        // 工具栏还没参与布局（例如向导栏初始 Collapsed）时拿不到实际宽度，
        // 此时按「可加宽」处理；等它显示出来时宽度通常来自整窗，不会再挤。
        if (double.IsNaN(host.ActualWidth) || host.ActualWidth <= 0)
            return true;

        double used = panel.Margin.Left + panel.Margin.Right;
        double extra = 0;

        foreach (var child in panel.Children.OfType<FrameworkElement>())
        {
            var width = double.IsNaN(child.Width) ? child.ActualWidth : child.Width;
            used += width + child.Margin.Left + child.Margin.Right;

            if (child is not SimpleButton sibling || sibling.Glyph != null) continue;
            if (double.IsNaN(sibling.Width) || sibling.Content is not string text) continue;
            if (!TryResolveByKeyword(text.Trim(), out _)) continue;

            var needed = MeasureTextWidth(sibling, text.Trim()) + ButtonChromeWidth + GlyphContentGap + DefaultGlyphSize;
            extra += Math.Max(0, needed - sibling.Width);
        }

        return used + extra <= host.ActualWidth + 0.5;
    }

    private static double MeasureTextWidth(SimpleButton button, string text)
    {
        var typeface = new Typeface(button.FontFamily, button.FontStyle, button.FontWeight, button.FontStretch);
        var pixelsPerDip = VisualTreeHelper.GetDpi(button).PixelsPerDip;
        var formatted = new FormattedText(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            typeface,
            button.FontSize,
            Brushes.Black,
            pixelsPerDip);
        return Math.Ceiling(formatted.WidthIncludingTrailingWhitespace);
    }

    private static ImageSource LoadIcon(string resourcePath)
    {
        lock (IconCacheLock)
        {
            if (IconCache.TryGetValue(resourcePath, out var cached)) return cached;

            var source = new DXImageExtension(resourcePath).ProvideValue(null) as ImageSource
                         ?? throw new InvalidOperationException($"内置 SVG 图标不存在：{resourcePath}");
            if (source.CanFreeze) source.Freeze();
            IconCache[resourcePath] = source;
            return source;
        }
    }
}
