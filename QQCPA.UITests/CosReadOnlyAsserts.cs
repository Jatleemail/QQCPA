using System;
using System.Collections.Generic;
using System.Globalization;
using COSXML;
using COSXML.CosException;
using COSXML.Model.Bucket;
using COSXML.Model.Object;
using COSXML.Model.Tag;
using QQCPA.FileServer;

namespace QQCPA.UITests;

/// <summary>
/// COS 只读断言辅助：L3 迁移对账与 L2 UI E2E 都通过这里列举/探查对象。
///
/// SDK 5.4.51 没有异步 API（GetBucketAsync/HeadObjectAsync 不存在），因此这里用同步请求；
/// 只做 GetBucket/HeadObject，绝不在本类里写对象。列举自动翻页到尽头（单页上限 1000），
/// 避免源/目标前缀对象数超过 1000 时只拿到第一页而误判缺失。
/// </summary>
public static class CosReadOnlyAsserts
{
    /// <summary>COS GetBucket 单页上限（服务端硬上限 1000）。</summary>
    private const string SinglePageMaxKeys = "1000";

    /// <summary>
    /// 列举指定前缀下的全部对象（不含 CommonPrefixes，即不把「子目录」当作对象返回），
    /// 自动按 marker 翻页直到 <c>isTruncated == false</c>。
    /// </summary>
    /// <param name="prefix">对象键前缀（可为空串表示桶根）。</param>
    /// <param name="delimiter">可选分隔符；传 "/" 时只返回当前层级对象，子目录归入 CommonPrefixes。</param>
    public static List<CosListItem> ListAll(string prefix, string? delimiter = null)
    {
        CosTestConfig.RequireCos();
        ArgumentNullException.ThrowIfNull(prefix);

        var client = CosTestConfig.CreateClient();
        var items = new List<CosListItem>();
        string? marker = null;

        while (true)
        {
            var request = new GetBucketRequest(CosTestConfig.Bucket);
            request.SetPrefix(prefix);
            request.SetMaxKeys(SinglePageMaxKeys);
            if (!string.IsNullOrEmpty(delimiter)) request.SetDelimiter(delimiter);
            if (!string.IsNullOrEmpty(marker)) request.SetMarker(marker);

            var result = client.GetBucket(request);
            if (result.listBucket == null)
            {
                throw new InvalidOperationException(
                    $"COS 列举前缀“{prefix}”失败：响应缺少 ListBucket 内容（HTTP {result.httpCode}）。");
            }

            var listBucket = result.listBucket;
            foreach (var contents in listBucket.contentsList ?? new List<ListBucket.Contents>())
            {
                items.Add(new CosListItem(
                    contents.key,
                    contents.size,
                    string.IsNullOrEmpty(contents.lastModified) ? default : ParseLastModified(contents.lastModified)));
            }

            if (!listBucket.isTruncated) break;

            // 翻页：优先用服务端 NextMarker；未设置 delimiter 时服务端常常不返回 NextMarker，
            // 此时按 COS 约定用本页最后一个 key 作为下一页的 marker。
            var nextMarker = !string.IsNullOrEmpty(listBucket.nextMarker)
                ? listBucket.nextMarker
                : listBucket.contentsList is { Count: > 0 } contentsList
                    ? contentsList[contentsList.Count - 1].key
                    : null;

            if (string.IsNullOrEmpty(nextMarker))
            {
                throw new InvalidOperationException(
                    $"COS 列举前缀“{prefix}”翻页停滞：isTruncated=true，但既无 NextMarker 也无对象可作 marker。");
            }

            // 防御：若服务端重复返回同一 marker，继续循环会无限打请求且拿不到新数据。
            if (string.Equals(nextMarker, marker, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"COS 列举前缀“{prefix}”翻页停滞：marker 未前进（“{marker}”）。");
            }

            marker = nextMarker;
        }

        return items;
    }

    /// <summary>
    /// Head 单个对象；对象不存在（HTTP 404 / NoSuchKey）返回 null，其余错误照常抛出，
    /// 避免把鉴权失败、网络故障等误判为「对象不存在」。
    /// </summary>
    public static CosObjectHead? HeadOrNull(string key)
    {
        CosTestConfig.RequireCos();
        ArgumentNullException.ThrowIfNull(key);

        var client = CosTestConfig.CreateClient();
        try
        {
            var result = client.HeadObject(new HeadObjectRequest(CosTestConfig.Bucket, key));

            // HeadObject 的 404 响应没有 XML 错误体，SDK 不会抛 CosServerException，
            // 而是返回 httpCode=404 的空结果；必须显式判 404，否则会被当成「存在但无元数据」。
            if (result.httpCode == 404) return null;
            if (result.httpCode < 200 || result.httpCode >= 300)
            {
                throw new CosServerException(result.httpCode, result.httpMessage);
            }

            return new CosObjectHead(result.size, ParseLastModified(result.lastModified));
        }
        catch (CosServerException ex) when (
            ex.statusCode == 404 || string.Equals(ex.errorCode, "NoSuchKey", StringComparison.Ordinal))
        {
            return null;
        }
    }

    /// <summary>
    /// HeadObject 的 Last-Modified 是 RFC1123 的 GMT 字符串；统一解析为 UTC，
    /// 让调用方可直接用 <see cref="DateTime"/> 做时间比较。
    /// </summary>
    private static DateTime ParseLastModified(string lastModified)
    {
        if (string.IsNullOrEmpty(lastModified))
        {
            throw new InvalidOperationException("COS HeadObject 响应缺少 Last-Modified 头。");
        }

        return DateTime.Parse(
            lastModified,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }
}

// 类型统一取 QQCPA.FileServer 中的 CosListItem / CosObjectHead（与 ICosStorage 同一套定义）；
// 2026-11-24 合并 COS 实现分支时删除此处本地副本，避免同命名空间遮蔽导致接口实现不匹配。
