using System;
using System.Net.Http;

namespace QQCPA.Helpers;

/// <summary>
/// 把聊天文件传输异常翻译成可操作的中文提示。
///
/// 背景（2026-09-16 手动测试）：FileServer 未启动时点「下载」弹的是英文套接字错误
/// （「由于目标计算机积极拒绝，无法连接」），对使用者毫无提示作用。判定口径与
/// ChatUploadManager.IsNetworkError 一致：只有**无状态码**的 HttpRequestException
/// 才是传输层失败（连接被拒/DNS 不通）；带状态码的是服务端已响应的 4xx/5xx，不算。
/// </summary>
public static class ChatFileErrorText
{
    /// <summary>传输层失败 → 提示启动 FileServer；其余异常原样透传消息
    /// （路径非法等本身已是可读中文，无须再译）。</summary>
    public static string ToDisplay(Exception ex) =>
        ex is HttpRequestException { StatusCode: null }
            ? "无法连接文件服务器，请确认 FileServer 已启动"
            : ex.Message;
}
