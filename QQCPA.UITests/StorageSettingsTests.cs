using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Configuration;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

public class StorageSettingsTests
{
    private static StorageSettings Load(params (string Key, string Value)[] values)
    {
        var dict = values.ToDictionary(v => v.Key, v => (string?)v.Value, StringComparer.OrdinalIgnoreCase);
        var config = new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
        return StorageSettings.Load(config);
    }

    [Fact] public void MissingMode_DefaultsToCos() => Assert.Equal(StorageMode.Cos, Load().Mode);

    [Fact] public void Local_IsCaseInsensitive() => Assert.Equal(StorageMode.Local, Load(("Storage:Mode", "local")).Mode);

    [Fact]
    public void InvalidMode_Throws()
        => Assert.Throws<InvalidOperationException>(() => Load(("Storage:Mode", "S3")));

    [Fact]
    public void Roots_DefaultToCurrentPaths()
    {
        var s = Load();
        Assert.Equal(@"C:\QQCPA_ChatFiles", s.ChatRoot);
        Assert.Equal(@"C:\QQCPA_ProjectFiles", s.ProjectFilesRoot);
        Assert.Equal(@"C:\QQCPA_Files", s.KnowledgeRoot);
        Assert.Equal(@"C:\QQCPA_LegacyFiles", s.LegacyRoot);
    }

    [Fact]
    public void KnowledgeRoot_DefaultsToFtpRoot()
        => Assert.Equal(@"D:\Files", Load(("FtpServer:RootPath", @"D:\Files")).KnowledgeRoot);

    [Fact]
    public void StorageJson_OverridesRoots()
    {
        var s = Load(
            ("Storage:Mode", "Local"),
            ("Storage:LegacyRoot", @"D:\Legacy"),
            ("FtpServer:RootPath", @"D:\Files"),
            ("Knowledge:RootPath", @"D:\Knowledge"),
            ("ProjectFiles:RootPath", @"D:\Projects"),
            ("Chat:RootPath", @"D:\Chat"));
        Assert.Equal(StorageMode.Local, s.Mode);
        Assert.Equal(@"D:\Chat", s.ChatRoot);
        Assert.Equal(@"D:\Projects", s.ProjectFilesRoot);
        Assert.Equal(@"D:\Knowledge", s.KnowledgeRoot);
        Assert.Equal(@"D:\Legacy", s.LegacyRoot);
    }
}
