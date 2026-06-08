using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace QQCPA.Config;

/// <summary>
/// 读取 AppConfig.xml 配置（匹配老系统 SageLightApplication.Lib.Helper.AppConfigModel）
/// 包含：客户信息、文件配置、BBS/QQ 链接、任务时间间隔等
/// </summary>
public class AppConfigModel
{
    #region 客户相关信息

    /// <summary>客户名称</summary>
    public string CustomerName { get; private set; } = "";

    /// <summary>客户 Logo 路径</summary>
    public string CustomerLogo { get; private set; } = "";

    /// <summary>客户网址</summary>
    public string CustomerWebsite { get; private set; } = "";

    #endregion

    #region 头像信息

    public string HeadImagePath { get; private set; } = "";

    #endregion

    #region 文件配置

    /// <summary>最大文件大小（KB），0 表示无限制</summary>
    public int FileMaxSize { get; private set; }

    /// <summary>文件自定义参数</summary>
    public string FileCustomParams { get; private set; } = "";

    /// <summary>最多上传文件数</summary>
    public int FileMaxUploads { get; private set; } = 10;

    /// <summary>允许的文件类型过滤</summary>
    public string FileFilter { get; private set; } = "";

    /// <summary>文件分块大小（KB）</summary>
    public int FileChunkSize { get; private set; } = 4194304;

    #endregion

    #region BBS / QQ 链接

    /// <summary>BBS 论坛 URL 模板</summary>
    public string BbsForumURL { get; private set; } = "";

    /// <summary>腾讯 QQ 链接模板</summary>
    public string TencentQQURL { get; private set; } = "";

    /// <summary>企业 BBS 主页</summary>
    public string CompanyBBSURL { get; private set; } = "";

    #endregion

    #region 任务时间间隔

    /// <summary>任务监控池间隔（ms）</summary>
    public int TaskMonitoringTimeSpan { get; private set; } = 2000;

    /// <summary>Popup 接收消息任务间隔（ms）</summary>
    public int PopupMessageTaskTimeSpan { get; private set; } = 5000;

    /// <summary>容错延迟（ms）</summary>
    public int CanDelayTimeSpan { get; private set; } = 3000;

    /// <summary>弹出消息消失时间（ms）</summary>
    public int PopUPDownTimeSpan { get; private set; } = 15000;

    #endregion

    #region 单例

    private static readonly Lazy<AppConfigModel> _instance = new(() => new AppConfigModel());
    public static AppConfigModel Instance => _instance.Value;

    private AppConfigModel()
    {
        var xmlPath = FindConfigPath("AppConfig.xml");
        if (File.Exists(xmlPath))
            LoadFromFile(xmlPath);
        else
            System.Diagnostics.Debug.WriteLine($"AppConfig.xml not found at: {xmlPath}");
    }

    #endregion

    #region XML 加载

    private static string FindConfigPath(string fileName)
    {
        // 1. 执行目录
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var path = Path.Combine(baseDir, fileName);
        if (File.Exists(path)) return path;

        // 2. 项目根目录（向上找）
        var dir = baseDir;
        for (int i = 0; i < 5; i++)
        {
            dir = Path.GetDirectoryName(dir);
            if (dir == null) break;
            path = Path.Combine(dir, fileName);
            if (File.Exists(path)) return path;
        }

        return Path.Combine(baseDir, fileName);
    }

    private void LoadFromFile(string filePath)
    {
        try
        {
            using var reader = XmlReader.Create(filePath);
            var document = XDocument.Load(reader);
            var settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var xe in document.Descendants("appSettings").Elements())
            {
                var key = xe.Attribute("key")?.Value;
                var val = xe.Attribute("value")?.Value;
                if (key != null && val != null)
                    settings[key] = val;
            }

            CustomerName = GetSetting(settings, "Customer_Name");
            CustomerLogo = GetSetting(settings, "Customer_Logo");
            CustomerWebsite = GetSetting(settings, "Customer_Website");
            HeadImagePath = GetSetting(settings, "HeadImage_Path");
            FileCustomParams = GetSetting(settings, "File_CustomParams");
            FileFilter = GetSetting(settings, "File_Filter");
            BbsForumURL = GetSetting(settings, "SageLightBBSurl");
            TencentQQURL = GetSetting(settings, "TencentUrl");
            CompanyBBSURL = GetSetting(settings, "CompanyBBSurl");

            FileMaxSize = GetIntSetting(settings, "File_MaxSize", 0);
            if (FileMaxSize == 0) FileMaxSize = int.MaxValue;
            FileMaxUploads = GetIntSetting(settings, "File_MaxUploads", 10);
            FileChunkSize = GetIntSetting(settings, "File_ChunkSize", 4194304);
            TaskMonitoringTimeSpan = GetIntSetting(settings, "TaskMonitoringTimeSpan", 2000);
            PopupMessageTaskTimeSpan = GetIntSetting(settings, "PopupMessageTaskTimeSpan", 5000);
            CanDelayTimeSpan = GetIntSetting(settings, "CanDelayTimeSpan", 3000);
            PopUPDownTimeSpan = GetIntSetting(settings, "PopUPDownTimeSpan", 15000);

            System.Diagnostics.Debug.WriteLine(
                $"AppConfig loaded: Customer={CustomerName}, BBS={BbsForumURL}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load AppConfig.xml: {ex.Message}");
        }
    }

    private static string GetSetting(Dictionary<string, string> settings, string key)
        => settings.TryGetValue(key, out var val) ? val : "";

    private static int GetIntSetting(Dictionary<string, string> settings, string key, int defaultValue)
    {
        if (settings.TryGetValue(key, out var val) && int.TryParse(val, out var result))
            return result;
        return defaultValue;
    }

    #endregion
}
