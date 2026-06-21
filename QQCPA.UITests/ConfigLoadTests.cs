using System.IO;
using QQCPA.Config;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 启动配置加载验证：AppConfig.xml / DataConfig.xml。
///
/// 程序启动时 <c>App.OnStartup → InitializeConfigs()</c> 会触发
/// <see cref="AppConfigModel"/> 与 <see cref="DataConfigModel"/> 单例初始化，
/// 从 XML 读取客户信息、字典、角色、页面模块等配置。本用例直接复用同一套加载逻辑
/// （两个 XML 均已 CopyToOutputDirectory 到测试输出目录），验证文件存在且被正确解析。
/// </summary>
public class ConfigLoadTests
{
    private readonly ITestOutputHelper _out;

    public ConfigLoadTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CFG-01 AppConfig.xml 正常加载（客户信息/文件/BBS 配置）")]
    public void TC_CFG_01_AppConfigLoads()
    {
        // 配置文件随生成复制到执行目录（与被测程序一致的加载来源）
        var path = Path.Combine(System.AppContext.BaseDirectory, "AppConfig.xml");
        Assert.True(File.Exists(path), $"AppConfig.xml 未复制到输出目录: {path}");

        var cfg = AppConfigModel.Instance;
        _out.WriteLine($"CustomerName={cfg.CustomerName}");
        _out.WriteLine($"BbsForumURL={cfg.BbsForumURL}");
        _out.WriteLine($"FileMaxUploads={cfg.FileMaxUploads}, FileChunkSize={cfg.FileChunkSize}");

        // 关键字段已从 XML 解析（appSettings 的 Customer_Name / SageLightBBSurl 等）
        Assert.False(string.IsNullOrWhiteSpace(cfg.CustomerName), "客户名称未从 AppConfig.xml 加载");
        Assert.Equal("北京全企会计师事务所", cfg.CustomerName);
        Assert.Contains("sagelightdefaul", cfg.BbsForumURL);
        Assert.Equal(10, cfg.FileMaxUploads);
        Assert.True(cfg.FileChunkSize > 0, "文件分块大小应为正数");
        // File_MaxSize 为空 → 代码回退到 int.MaxValue（无限制）
        Assert.True(cfg.FileMaxSize > 0, "FileMaxSize 空值应回退为无限制");
    }

    [Fact(DisplayName = "TC-CFG-02 DataConfig.xml 正常加载（角色/字典/页面模块）")]
    public void TC_CFG_02_DataConfigLoads()
    {
        var path = Path.Combine(System.AppContext.BaseDirectory, "DataConfig.xml");
        Assert.True(File.Exists(path), $"DataConfig.xml 未复制到输出目录: {path}");

        var cfg = DataConfigModel.Instance;
        _out.WriteLine($"PageModules={cfg.ModuleIDByPage.Count}, Roles={cfg.RoleDictionary.Count}, " +
                       $"ProjectStatus={cfg.ProjectStatus.Count}, ContractStatus={cfg.ContractStatus.Count}, " +
                       $"CustomerType={cfg.CustomerType.Count}");

        // RightsConfig / DictionaryConfig / PageConfig 三大节点至少有一个解析出内容，
        // 证明 XML 结构被正确读取（与 App 启动日志同源）。
        var total = cfg.ModuleIDByPage.Count + cfg.RoleDictionary.Count
                    + cfg.ProjectStatus.Count + cfg.ContractStatus.Count
                    + cfg.CustomerType.Count + cfg.CustomerStatus.Count;
        Assert.True(total > 0, "DataConfig.xml 未解析出任何配置项（文件缺失或结构异常）");
    }
}
