using System;
using System.Net;
using System.Net.Http;
using QQCPA.Helpers;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 聊天文件异常 → 用户可读提示的翻译规则。
///
/// 背景（2026-09-16 手动测试）：FileServer 未启动时点「下载」弹的是英文套接字错误
/// （「由于目标计算机积极拒绝，无法连接」），对使用者毫无提示作用。翻译规则与
/// ChatUploadManager.IsNetworkError 同口径：只有**无状态码**的 HttpRequestException
/// 才是传输层失败（连接被拒/DNS 不通），带状态码的是服务端已响应的 4xx/5xx。
/// </summary>
public class ChatFileErrorTextTests
{
    [Fact(DisplayName = "TC-CHATERR-01 连接类失败（无状态码 HttpRequestException）→ 提示启动 FileServer")]
    public void TransportFailure_HintsFileServerNotStarted()
    {
        // HttpClient 连接被拒抛的就是无状态码的 HttpRequestException（TC-FSDL-02 已实证）
        var ex = new HttpRequestException("由于目标计算机积极拒绝，无法连接。 (localhost:5000)");
        var text = ChatFileErrorText.ToDisplay(ex);
        Assert.Contains("无法连接文件服务器", text);
        Assert.Contains("FileServer", text);   // 要给出可操作的动作：启动它
    }

    [Fact(DisplayName = "TC-CHATERR-02 服务端已响应的错误（带状态码）→ 不误报为连接失败")]
    public void ServerRespondedError_NotReportedAsConnectionFailure()
    {
        // EnsureSuccessStatusCode 抛的 HttpRequestException 带非空 StatusCode：服务端在线
        var ex = new HttpRequestException(message: "响应状态代码未指示成功: 404",
            inner: null, statusCode: HttpStatusCode.NotFound);
        Assert.DoesNotContain("无法连接文件服务器", ChatFileErrorText.ToDisplay(ex));
    }

    [Fact(DisplayName = "TC-CHATERR-03 其他异常 → 原样透传消息（如路径非法的中文ArgumentException）")]
    public void OtherException_PassesMessageThrough()
    {
        var ex = new ArgumentException("相对路径不能包含 ..");
        Assert.Equal("相对路径不能包含 ..", ChatFileErrorText.ToDisplay(ex));
    }
}
