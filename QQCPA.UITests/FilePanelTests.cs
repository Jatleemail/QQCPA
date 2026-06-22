using QQCPA.Controls;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA App")]
public class FilePanelTests
{
    [Fact(DisplayName = "TC-FILEPANEL-01 ListFiles 按文件夹前缀过滤")]
    public void TC_FILEPANEL_01_ListFiles_FilteredByFolderPrefix()
    {
        // 测试宿主下 ConfigurationManager 取不到连接串，需通过环境变量注入
        TestConfigBootstrap.Ensure();
        // ListFiles 静态：不依赖 UI 实例，无需 STA 线程
        var files = FilePanel.ListFiles("/Customer/Cust", 12345);
        Assert.NotNull(files);
        // 不断言数量（测试库可能无记录），只断言过滤正确
        Assert.All(files, f => Assert.StartsWith("/Customer/Cust12345", f.Path ?? ""));
    }
}
