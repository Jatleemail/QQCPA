using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using COSXML;
using COSXML.CosException;
using COSXML.Model.Object;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// CosReadOnlyAsserts 的真实桶直连测试。
///
/// 测试数据写 <c>QQCPA/_test/</c> 前缀（该前缀可写，生产前缀 <c>QQCPA/</c> 的只读约束不适用于测试数据）；
/// 每次运行使用随机子前缀避免并发/残留互串，每个用例创建的键都记入 <see cref="_createdKeys"/>，
/// 由 <see cref="Dispose"/> 逐个删除。写入 1005 个对象是为了逼出「单页最多 1000 条」的翻页分支。
/// </summary>
[Collection("QQCPA CosTestBase")]
[Trait("Category", "CosTestBase")]
public class CosReadOnlyAssertsTests : IDisposable
{
    /// <summary>测试数据根前缀（可写；生产前缀只读约束不适用于 _test/）。</summary>
    private const string TestRootPrefix = "QQCPA/_test/";

    /// <summary>翻页用例的对象数：1005 = 1000（单页上限）+ 5，保证至少翻两页。</summary>
    private const int SeedCount = 1005;

    /// <summary>写入/清理的并发度：1005 个小对象串行太慢，但也不宜压垮桶。</summary>
    private const int MaxParallelism = 8;

    private readonly CosXmlServer _client;
    private readonly ConcurrentBag<string> _createdKeys = new();
    private readonly string _runPrefix;

    public CosReadOnlyAssertsTests()
    {
        CosTestConfig.RequireCos();
        _client = CosTestConfig.CreateClient();
        _runPrefix = $"{TestRootPrefix}CosReadOnlyAsserts/{Guid.NewGuid():N}/";
    }

    [Fact(DisplayName = "TC-COS-01 ListAll 翻页聚合 1005 个对象（跨单页 1000 上限）")]
    public void ListAll_AggregatesAllObjectsAcrossPages()
    {
        var expectedSizes = new ConcurrentDictionary<string, int>(StringComparer.Ordinal);

        Parallel.For(0, SeedCount, new ParallelOptions { MaxDegreeOfParallelism = MaxParallelism }, i =>
        {
            var key = $"{_runPrefix}page/{i:D4}.txt";
            var body = MakeBody(i);
            PutObject(key, body);
            expectedSizes[key] = body.Length;
        });

        var all = CosReadOnlyAsserts.ListAll(_runPrefix + "page/");

        // 数量必须等于 SeedCount（>1000）：只拿第一页会少 5 个。
        Assert.Equal(SeedCount, all.Count);
        // ToDictionary 同时证明没有重复键（翻页拼接不能重复对象）。
        var actualSizes = all.ToDictionary(item => item.Key, item => item.Size, StringComparer.Ordinal);
        Assert.Equal(expectedSizes.Count, actualSizes.Count);
        foreach (var expected in expectedSizes)
        {
            Assert.True(actualSizes.TryGetValue(expected.Key, out var actualSize),
                $"ListAll 缺少对象：{expected.Key}");
            Assert.Equal(expected.Value, actualSize);
        }
    }

    [Fact(DisplayName = "TC-COS-02 ListAll 指定 delimiter 时只返回当前层级对象")]
    public void ListAll_WithDelimiter_ReturnsOnlyCurrentLevel()
    {
        var rootA = _runPrefix + "delim/root-a.txt";
        var rootB = _runPrefix + "delim/root-b.txt";
        PutObject(rootA, MakeBody(1));
        PutObject(rootB, MakeBody(2));
        PutObject(_runPrefix + "delim/sub/nested.txt", MakeBody(3));

        var all = CosReadOnlyAsserts.ListAll(_runPrefix + "delim/", "/");

        // 子目录 sub/ 归入 CommonPrefixes，本接口只返回 Contents。
        Assert.Equal(
            new[] { rootA, rootB },
            all.Select(item => item.Key).OrderBy(key => key, StringComparer.Ordinal).ToArray());
    }

    [Fact(DisplayName = "TC-COS-03 HeadOrNull：存在键返回 Head，不存在键（404/NoSuchKey）返回 null")]
    public void HeadOrNull_ReturnsHeadForExistingKeyAndNullForMissingKey()
    {
        var key = _runPrefix + "head/exists.txt";
        var body = MakeBody(7);
        PutObject(key, body);

        var head = CosReadOnlyAsserts.HeadOrNull(key);

        Assert.NotNull(head);
        Assert.Equal(body.Length, head!.Size);
        // HeadObject 的 Last-Modified 是 RFC1123 GMT，解析后应为 UTC 且是刚写入的时间。
        Assert.Equal(DateTimeKind.Utc, head.LastModified.Kind);
        Assert.True(head.LastModified > DateTime.UtcNow.AddMinutes(-10),
            $"LastModified 不合理：{head.LastModified:O}");

        Assert.Null(CosReadOnlyAsserts.HeadOrNull(_runPrefix + "head/missing.txt"));
    }

    [Fact(DisplayName = "TC-COS-04 测试数据处理后 QQCPA/_test/ 前缀为空")]
    public void TestPrefix_IsEmptyAfterTests()
    {
        // 每个用例都在 Dispose 里删掉自己创建的对象；本用例不写数据，可在任意顺序下运行。
        Assert.Empty(CosReadOnlyAsserts.ListAll(TestRootPrefix));
    }

    /// <summary>
    /// 生成小文件内容：长度 1~10 字节、字符随序号变化，便于校验 Size 映射没有串位。
    /// </summary>
    private static byte[] MakeBody(int seed)
    {
        var length = seed % 10 + 1;
        return Encoding.UTF8.GetBytes(new string((char)('a' + seed % 26), length));
    }

    /// <summary>写入单个小对象；先登记键再上传，保证 Dispose 一定能清理。</summary>
    private void PutObject(string key, byte[] body)
    {
        _createdKeys.Add(key);
        _client.PutObject(new PutObjectRequest(CosTestConfig.Bucket, key, body));
    }

    /// <summary>逐个删除本用例创建的对象（并发执行，但每键一个 DeleteObject 请求）。</summary>
    public void Dispose()
    {
        if (_createdKeys.IsEmpty) return;

        var failures = new ConcurrentQueue<Exception>();
        Parallel.ForEach(_createdKeys, new ParallelOptions { MaxDegreeOfParallelism = MaxParallelism }, key =>
        {
            try
            {
                _client.DeleteObject(new DeleteObjectRequest(CosTestConfig.Bucket, key));
            }
            catch (CosServerException ex) when (ex.statusCode == 404 || ex.errorCode == "NoSuchKey")
            {
                // 已不存在：清理是幂等的，不当作失败。
            }
            catch (Exception ex)
            {
                failures.Enqueue(ex);
            }
        });

        _createdKeys.Clear();
        if (!failures.IsEmpty)
        {
            throw new InvalidOperationException(
                $"测试数据清理失败：{failures.Count} 个对象删除报错，首个错误：{failures.First().Message}");
        }
    }
}

/// <summary>
/// 本集合专用于 <see cref="CosReadOnlyAssertsTests"/>：它的 TC-COS-04 断言整个
/// <c>QQCPA/_test/</c> 前缀为空，而 L2 UI E2E（CosUiE2EFacts）会在同一前缀下写测试对象。
/// <c>DisableParallelization = true</c>（对齐 <see cref="BackendCollection"/> 的既有做法）
/// 保证本集合不与其它集合并行运行，从而不会读到 UI 用例正在写入的 <c>_test/</c> 对象。
/// 该类不使用 AppFixture，单独成集合没有额外的应用启动成本。
/// </summary>
[CollectionDefinition("QQCPA CosTestBase", DisableParallelization = true)]
public sealed class CosTestBaseCollection { }
