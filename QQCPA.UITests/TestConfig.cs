using System;
using System.IO;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;

namespace QQCPA.UITests;

/// <summary>
/// 测试通用配置：被测程序路径、登录凭据、超时、产物目录。
/// </summary>
public static class TestConfig
{
    public const string LoginName = "liujw";
    public const string Password = "961217";

    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);

    /// <summary>被测程序绝对路径（相对解决方案 QQCPA/bin/Debug/net9.0-windows/QQCPA.exe）。</summary>
    public static string AppPath
    {
        get
        {
            // 测试运行目录：QQCPA.UITests/bin/Debug/net9.0-windows
            var baseDir = AppContext.BaseDirectory;
            var solutionDir = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", ".."));
            return Path.Combine(solutionDir, "QQCPA", "bin", "Debug", "net9.0-windows", "QQCPA.exe");
        }
    }

    /// <summary>测试产物（截图）目录。</summary>
    public static string ArtifactsDir
    {
        get
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "artifacts");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
