using COSXML.Model.Bucket;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// Task 0 spike：证明 Tencent.QCloud.Cos.Sdk 5.4.51（仅 netstandard2.0 资产）
/// 能在 net9.0-windows 的测试进程里加载，并用 appsettings.local.json 的固定密钥发起真实请求。
/// 本用例同时是「测试环境 → COS 桶」连通性探针，命中真实桶（只读列举），零写入。
/// </summary>
[Trait("Category", "CosSpike")]
public class CosSdkSpikeTests
{
    [Fact(DisplayName = "TC-COS-00 COS SDK 可加载并连通桶（列 1 个对象）")]
    public void Spike_CanHeadKnownKey()
    {
        CosTestConfig.RequireCos();
        var client = CosTestConfig.CreateClient();

        // 不写死对象键（桶内容随迁移变化）：列桶根 1 条即可证明 SDK 加载、签名、网络均正常。
        // 若要 HeadObject，可先用本请求返回的 contentsList[0].key 再发 HeadObjectRequest。
        var request = new GetBucketRequest(CosTestConfig.Bucket);
        request.SetMaxKeys("1");
        var result = client.GetBucket(request);

        Assert.Equal(200, result.httpCode);
        Assert.NotNull(result.listBucket);
        Assert.NotNull(result.listBucket.contentsList);
        Assert.NotEmpty(result.listBucket.contentsList);
    }
}
