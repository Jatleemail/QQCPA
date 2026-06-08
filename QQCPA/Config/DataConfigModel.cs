using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace QQCPA.Config;

/// <summary>
/// 读取 DataConfig.xml 配置（C:\Work\QQCPACRM\...\DataConfig.xml）。
/// 匹配老系统 SageLightApplication.Models.DataConfigModel 的全部功能。
/// </summary>
public class DataConfigModel
{
    #region 页面对应模块ID配置字段

    /// <summary>
    /// 页面对应模块ID信息（如 CustomerPage → "002001"）
    /// </summary>
    public Dictionary<string, string> ModuleIDByPage { get; private set; } = new();

    #endregion

    #region 流程信息配置字段

    public Dictionary<string, short> FlowNodeCirculationMethod { get; private set; } = new();

    #endregion

    #region 合同信息配置字段

    public Dictionary<string, short> ContractStatus { get; private set; } = new();

    #endregion

    #region 发票信息配置字段

    public Dictionary<string, FlowStatus> InvoiceStatus { get; private set; } = new();

    #endregion

    #region 财务类型

    public Dictionary<string, short> InvoiceType { get; private set; } = new();

    #endregion

    #region 客户信息配置字段

    public Dictionary<string, short> CustomerType { get; private set; } = new();
    public Dictionary<string, short> CustomerStatus { get; private set; } = new();

    #endregion

    #region 用户相关配置字段

    /// <summary>角色字典（如 PM→44, Sales→45）</summary>
    public Dictionary<string, short> RoleDictionary { get; private set; } = new();

    public Dictionary<string, short> Qualifications { get; private set; } = new();
    public Dictionary<string, short> UserStatus { get; private set; } = new();

    /// <summary>超级角色编号</summary>
    public Dictionary<string, short> SupperRole { get; private set; } = new();

    /// <summary>合同管理员角色编号</summary>
    public Dictionary<string, short> ContractAdminRole { get; private set; } = new();

    /// <summary>项目修改角色编号</summary>
    public Dictionary<string, short> ProjectChangeRoles { get; private set; } = new();

    #endregion

    #region 项目相关配置字段

    public Dictionary<string, string> ProjectListModuleID { get; private set; } = new();
    public Dictionary<string, FlowStatus> ProjectStatus { get; private set; } = new();
    public Dictionary<string, string> TargetTypeList { get; private set; } = new();

    #endregion

    #region 单例

    private static readonly Lazy<DataConfigModel> _instance = new(() => new DataConfigModel());
    public static DataConfigModel Instance => _instance.Value;

    private DataConfigModel()
    {
        var xmlPath = FindConfigPath("DataConfig.xml");
        if (File.Exists(xmlPath))
            LoadFromFile(xmlPath);
        else
            System.Diagnostics.Debug.WriteLine($"DataConfig.xml not found at: {xmlPath}");
    }

    #endregion

    #region XML 加载

    /// <summary>
    /// 查找配置文件路径：先找执行目录，再找项目根目录，最后找上级目录
    /// </summary>
    private static string FindConfigPath(string fileName)
    {
        // 1. 执行目录
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var path = Path.Combine(baseDir, fileName);
        if (File.Exists(path)) return path;

        // 2. 项目根目录（向上找4层: bin/Debug/net9.0-windows/）
        var dir = baseDir;
        for (int i = 0; i < 5; i++)
        {
            dir = Path.GetDirectoryName(dir);
            if (dir == null) break;
            path = Path.Combine(dir, fileName);
            if (File.Exists(path)) return path;
        }

        // 3. 老系统路径兜底
        path = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "SageLight", fileName);
        if (File.Exists(path)) return path;

        return Path.Combine(baseDir, fileName); // 返回默认路径
    }

    private void LoadFromFile(string filePath)
    {
        try
        {
            using var reader = XmlReader.Create(filePath);
            var document = XDocument.Load(reader);

            // === RightsConfig ===
            var rightsElements = document.Descendants("RightsConfig").Elements();
            foreach (var sxe in rightsElements)
            {
                switch (sxe.Name.ToString())
                {
                    case "Roles":
                        RoleDictionary = InitDictionary(sxe.Elements());
                        break;
                    case "SuperRoles":
                        SupperRole = InitDictionary(sxe.Elements());
                        break;
                    case "ProjectChangeRoles":
                        ProjectChangeRoles = InitDictionary(sxe.Elements());
                        break;
                    case "ContractAdminRoles":
                        ContractAdminRole = InitDictionary(sxe.Elements());
                        break;
                }
            }

            // === DictionaryConfig ===
            var dictElements = document.Descendants("DictionaryConfig").Elements();
            foreach (var sxe in dictElements)
            {
                switch (sxe.Name.ToString())
                {
                    case "ContractStatus":
                        ContractStatus = InitDictionary(sxe.Elements());
                        break;
                    case "CustomerType":
                        CustomerType = InitDictionary(sxe.Elements());
                        break;
                    case "InvoiceType":
                        InvoiceType = InitDictionary(sxe.Elements());
                        break;
                    case "CustomerStatus":
                        CustomerStatus = InitDictionary(sxe.Elements());
                        break;
                    case "Qualifications":
                        Qualifications = InitDictionary(sxe.Elements());
                        break;
                    case "UserStatus":
                        UserStatus = InitDictionary(sxe.Elements());
                        break;
                    case "FlowStatus":
                        ProjectStatus = InitFlowDictionary(sxe.Elements());
                        break;
                    case "InvoiceFlowStatus":
                        InvoiceStatus = InitFlowDictionary(sxe.Elements());
                        break;
                    case "FlowNodeCirculationMethod":
                        FlowNodeCirculationMethod = InitDictionary(sxe.Elements());
                        break;
                    case "PayableTarget":
                        TargetTypeList = InitStringDictionary(sxe.Elements());
                        break;
                }
            }

            // === PageConfig ===
            var pageElements = document.Descendants("PageConfig").Elements();
            ModuleIDByPage = InitStringDictionary(pageElements);

            System.Diagnostics.Debug.WriteLine(
                $"DataConfig loaded: {ModuleIDByPage.Count} page modules, " +
                $"{ProjectStatus.Count} project statuses, {RoleDictionary.Count} roles");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load DataConfig.xml: {ex.Message}");
        }
    }

    private static Dictionary<string, short> InitDictionary(IEnumerable<XElement> elements)
    {
        var dic = new Dictionary<string, short>();
        foreach (var xe in elements)
        {
            var name = xe.Attribute("name")?.Value;
            var valueStr = xe.Attribute("value")?.Value;
            if (name != null && valueStr != null && short.TryParse(valueStr, out var val))
                dic[name] = val;
        }
        return dic;
    }

    private static Dictionary<string, string> InitStringDictionary(IEnumerable<XElement> elements)
    {
        var dic = new Dictionary<string, string>();
        foreach (var xe in elements)
        {
            var name = xe.Attribute("name")?.Value;
            var value = xe.Attribute("value")?.Value;
            if (name != null && value != null)
                dic[name] = value;
        }
        return dic;
    }

    private static Dictionary<string, FlowStatus> InitFlowDictionary(IEnumerable<XElement> elements)
    {
        var dic = new Dictionary<string, FlowStatus>();
        foreach (var xe in elements)
        {
            var name = xe.Attribute("name")?.Value;
            var valueStr = xe.Attribute("value")?.Value;
            if (name == null || valueStr == null) continue;

            var status = new FlowStatus
            {
                DatabaseValue = int.Parse(valueStr),
                CanModify = xe.Attribute("Modify")?.Value == "True"
            };
            dic[name] = status;
        }
        return dic;
    }

    #endregion
}

/// <summary>
/// 流程状态：数据库值 + 是否允许修改
/// </summary>
public class FlowStatus
{
    public int DatabaseValue { get; set; }
    public bool CanModify { get; set; }
}
