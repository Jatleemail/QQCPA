using System;
using System.IO;
using QQCPA.CosMigrator;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

public class MigratorOptionsTests : IDisposable
{
    private readonly string _dir;

    public MigratorOptionsTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), "qqcpa-migrator-config-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { /* 尽力而为 */ }
    }

    [Fact]
    public void ParsesImportCommand_WithDefaults()
    {
        var command = Assert.IsType<ImportCommand>(MigratorOptions.Parse(new[]
        {
            "import", "--source-root", @"D:\Upload", "--conn", "Server=localhost;Database=sagelightdb"
        }));

        Assert.Equal(Environment.CurrentDirectory, command.FileServerDir);
        Assert.Equal(@"D:\Upload", command.SourceRoot);
        Assert.Equal("auto", command.Dest);
        Assert.Equal("local", command.Source);
        Assert.True(command.IncludeRoot);
        Assert.False(command.DryRun);
        Assert.False(command.Move);
        Assert.Equal("length", command.Verify);
        Assert.Equal(string.Empty, command.KnownGaps);
        Assert.Equal("file-migration-report.csv", command.Report);
        Assert.Equal(8, command.Concurrency);
    }

    [Fact]
    public void ParsesSyncCommand()
    {
        var command = Assert.IsType<SyncCommand>(MigratorOptions.Parse(new[]
        {
            "sync", "--from", "local", "--to", "cos", "--fileserver-dir", @"C:\FS",
            "--report", "r.csv", "--conn", "x", "--known-gaps", "g.csv"
        }));

        Assert.Equal(@"C:\FS", command.FileServerDir);
        Assert.Equal("local", command.From);
        Assert.Equal("cos", command.To);
        Assert.Equal("r.csv", command.Report);
        Assert.Equal("x", command.Conn);
        Assert.Equal("g.csv", command.KnownGaps);
    }

    [Fact]
    public void ParsesLegacyNoSubcommand_ForBackwardCompatibility()
    {
        var command = Assert.IsType<LegacyCosCopyCommand>(MigratorOptions.Parse(new[]
        {
            "--conn", "x", "--source-prefix", "p", "--dest-prefix", "d",
            "--dry-run", "--include-root", "--concurrency", "4"
        }));

        Assert.Equal("x", command.Conn);
        Assert.Equal("p", command.SourcePrefix);
        Assert.Equal("d", command.DestPrefix);
        Assert.True(command.DryRun);
        Assert.True(command.IncludeRoot);
        Assert.Equal(4, command.Concurrency);
    }

    [Fact]
    public void InvalidMode_Throws()
        => Assert.Throws<ArgumentException>(() => MigratorOptions.Parse(new[]
        {
            "import", "--source-root", @"D:\Upload", "--conn", "x", "--dest", "s3"
        }));

    [Fact]
    public void HashVerify_ThrowsNotSupported()
        => Assert.Throws<ArgumentException>(() => MigratorOptions.Parse(new[]
        {
            "import", "--source-root", @"D:\Upload", "--conn", "x", "--verify", "hash"
        }));

    [Fact]
    public void MissingRequiredValue_Throws()
        => Assert.Throws<ArgumentException>(() => MigratorOptions.Parse(new[]
        {
            "import", "--conn", "x"
        }));

    [Fact]
    public void StorageConfig_ReadsStorageJsonAndCos()
    {
        File.WriteAllText(Path.Combine(_dir, "appsettings.json"), """
            {
              "FtpServer": { "RootPath": "C:/Files" },
              "Cos": { "Bucket": "b", "Region": "r" }
            }
            """);
        File.WriteAllText(Path.Combine(_dir, "appsettings.local.json"), """
            { "Cos": { "SecretId": "id", "SecretKey": "key" } }
            """);
        File.WriteAllText(Path.Combine(_dir, "storage.json"), """
            {
              "Storage": { "Mode": "Local", "LegacyRoot": "D:/Legacy" },
              "ProjectFiles": { "RootPath": "D:/Proj" },
              "Chat": { "RootPath": "D:/Chat" }
            }
            """);

        var config = StorageConfig.Load(_dir);

        Assert.Equal(StorageMode.Local, config.Settings.Mode);
        Assert.Equal("D:/Chat", config.Settings.ChatRoot);
        Assert.Equal("D:/Proj", config.Settings.ProjectFilesRoot);
        Assert.Equal("C:/Files", config.Settings.KnowledgeRoot);
        Assert.Equal("D:/Legacy", config.Settings.LegacyRoot);
        Assert.Equal("b", config.CosBucket);
        Assert.Equal("r", config.CosRegion);
        Assert.True(config.HasCosCredentials);

        var roots = config.ToRoots();
        Assert.Equal("D:/Chat", roots.ChatRoot);
        Assert.Equal("D:/Proj", roots.ProjectFilesRoot);
        Assert.Equal("C:/Files", roots.KnowledgeRoot);
        Assert.Equal("D:/Legacy", roots.LegacyRoot);
    }
}
