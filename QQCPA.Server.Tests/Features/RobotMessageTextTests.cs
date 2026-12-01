using QQCPA.Server.Features.UC013_ProjectChat;
using Xunit;

namespace QQCPA.Server.Tests.Features;

public class RobotMessageTextTests
{
    [Fact]
    public void BuildTextMessage_with_url_embeds_project_link()
        => Assert.Equal(
            "【QQCPA·[某项目](https://x.hn.takin.cc/projects/390)】张三：今晚发版",
            RobotMessageText.BuildTextMessage(
                "某项目", "张三", "今晚发版", "https://x.hn.takin.cc/projects/390"));

    [Fact]
    public void BuildTextMessage_without_url_is_plain_text()
        => Assert.Equal(
            "【QQCPA·某项目】张三：今晚发版",
            RobotMessageText.BuildTextMessage("某项目", "张三", "今晚发版", null));

    [Fact]
    public void ProjectNameMarkdown_escapes_brackets_and_backslash()
    {
        Assert.Equal(
            "[测试\\[一\\]期](https://x/projects/1)",
            RobotMessageText.ProjectNameMarkdown("测试[一]期", "https://x/projects/1"));
        Assert.Equal(
            "[测试\\\\一\\\\期](https://x/projects/1)",
            RobotMessageText.ProjectNameMarkdown("测试\\一\\期", "https://x/projects/1"));
    }

    [Fact]
    public void BuildProjectUrl_trims_and_falls_back_to_null()
    {
        Assert.Null(RobotMessageText.BuildProjectUrl(1, null));
        Assert.Null(RobotMessageText.BuildProjectUrl(1, "  "));
        Assert.Equal("https://x/projects/390", RobotMessageText.BuildProjectUrl(390, "https://x/"));
        Assert.Equal("http://localhost:5002/projects/1", RobotMessageText.BuildProjectUrl(1, "http://localhost:5002"));
    }

    [Fact]
    public void BuildTitle_is_prefixed_with_app_name()
        => Assert.Equal("QQCPA·某项目", RobotMessageText.BuildTitle("某项目"));

    [Fact]
    public void BuildUploadMessage_lists_files_with_chat_domain()
        => Assert.Equal(
            "【QQCPA·[某项目](https://x/projects/1)】张三 上传了文件 a.pdf、b.docx（聊天）",
            RobotMessageText.BuildUploadMessage(
                "某项目", "张三", new[] { "a.pdf", "b.docx" }, "https://x/projects/1"));
}
