using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.CosMigrator;
using Xunit;

namespace QQCPA.UITests;

public class ReconcilerTests
{
    [Theory]
    [InlineData("Knowledge/File/ServiceSystem/1/a.doc", "Knowledge/File/ServiceSystem/1/a.doc")]
    [InlineData("MyFiles/7/a.txt", "MyFiles/7/a.txt")]
    [InlineData("Customer/Cust1/a.pdf", "Customer/Cust1/a.pdf")]
    [InlineData("BBS/14339/a.jpg", "Legacy/BBS/14339/a.jpg")]
    [InlineData("System/x/a.txt", "Legacy/System/x/a.txt")]
    public void RuntimeKey_MapsKnownPrefixes(string rel, string expected)
        => Assert.Equal(expected, DbPathRules.RuntimeLogicalKey(rel));

    private static Reconciler WithKeys(params string[] keys)
    {
        var set = new HashSet<string>(keys);
        return new Reconciler(key => Task.FromResult(set.Contains(key)));
    }

    [Fact]
    public async Task ImportKeyMissing_RuntimeKeyPresent_IsVerified()
    {
        var record = new DbRecordRef(
            "File_Management",
            "Upload/MyFiles/7/a.txt",
            "QQCPA/Legacy/MyFiles/7/a.txt",
            "MyFiles/7/a.txt",
            "7/a.txt");
        using var report = new StringWriter();

        var summary = await WithKeys("QQCPA/MyFiles/7/a.txt")
            .RunAsync(new[] { record }, new HashSet<string>(), report, CancellationToken.None);

        Assert.Equal(1, summary.Checked);
        Assert.Equal(1, summary.Verified);
        Assert.Equal(0, summary.Missing);
    }

    [Fact]
    public async Task BothKeysMissing_IsMissing()
    {
        var record = new DbRecordRef(
            "File_Management", "Upload/Knowledge/x.doc", "QQCPA/Knowledge/x.doc", null, "x.doc");
        using var report = new StringWriter();

        var summary = await WithKeys()
            .RunAsync(new[] { record }, new HashSet<string>(), report, CancellationToken.None);

        Assert.Equal(1, summary.Missing);
        Assert.Contains("verify-miss", report.ToString());
    }

    [Fact]
    public async Task KnownGap_IsNotCountedAsMissing()
    {
        var record = new DbRecordRef(
            "File_Management", "Upload/Knowledge/x.doc", "QQCPA/Knowledge/x.doc", null, "x.doc");
        using var report = new StringWriter();

        var summary = await WithKeys()
            .RunAsync(new[] { record }, new HashSet<string> { "Upload/Knowledge/x.doc" },
                report, CancellationToken.None);

        Assert.Equal(0, summary.Checked);
        Assert.Equal(1, summary.KnownGap);
        Assert.Equal(0, summary.Missing);
        Assert.Contains("known-gap", report.ToString());
    }

    [Fact]
    public async Task NoRuntimeKey_ChecksImportKeyOnly()
    {
        var record = new DbRecordRef(
            "File_Management", "Upload/Knowledge/x.doc", "QQCPA/Knowledge/x.doc", null, "x.doc");
        using var report = new StringWriter();

        var summary = await WithKeys("QQCPA/Knowledge/x.doc")
            .RunAsync(new[] { record }, new HashSet<string>(), report, CancellationToken.None);

        Assert.Equal(1, summary.Verified);
        Assert.Equal(0, summary.Missing);
    }

    [Fact]
    public async Task Report_ContainsVerifyMissAndKnownGapRows()
    {
        var missing = new DbRecordRef(
            "File_Management", "Upload/Knowledge/miss.doc", "QQCPA/Knowledge/miss.doc", null, "miss.doc");
        var knownGap = new DbRecordRef(
            "File_Management", "Upload/Knowledge/gap.doc", "QQCPA/Knowledge/gap.doc", null, "gap.doc");
        using var report = new StringWriter();

        await WithKeys().RunAsync(new[] { missing, knownGap },
            new HashSet<string> { "Upload/Knowledge/gap.doc" }, report, CancellationToken.None);

        var text = report.ToString();
        Assert.Contains("verify-miss", text);
        Assert.Contains("known-gap", text);
        Assert.Contains("miss.doc", text);
        Assert.Contains("gap.doc", text);
    }
}
