using COSXML;
using COSXML.Auth;
using COSXML.Common;
using COSXML.CosException;
using COSXML.Model.Bucket;
using COSXML.Model.Object;
using COSXML.Model.Tag;
using System;
using System.Collections.Generic;
using System.IO;

namespace QQCPA.FileServer;

/// <summary>对象头信息（HeadObject 结果）。</summary>
public sealed record CosObjectHead(long Size, DateTime LastModified);

/// <summary>列举结果中的一行对象。</summary>
public sealed record CosListItem(string Key, long Size, DateTime LastModified);

/// <summary>列举结果：对象 + 公共前缀（delimiter 模式）+ 是否截断。</summary>
public sealed record CosListResult(IReadOnlyList<CosListItem> Items,
    IReadOnlyList<string> CommonPrefixes, bool Truncated);

/// <summary>
/// COS 访问的薄封装（全键语义：调用方传完整键，含根前缀如 QQCPA/…）。
/// 404（对象不存在）统一表现为返回 null，其余异常原样上抛。
/// </summary>
public interface ICosStorage
{
    /// <summary>上传对象（幂等覆盖）。可 Seek 且长度 >5GB 的流抛 InvalidOperationException（单次 PutObject 上限，spec 2026-11-22）。</summary>
    Task PutObjectAsync(string key, Stream content);

    /// <summary>读取整个对象；不存在返回 null。返回的流 Dispose 时删除承载它的临时文件。</summary>
    Task<Stream?> GetObjectAsync(string key);

    /// <summary>按 [first, last] 读取（last 超对象末尾由 COS 截断）；不存在返回 null。</summary>
    Task<Stream?> GetObjectRangeAsync(string key, long first, long last);

    /// <summary>取对象头；不存在返回 null。</summary>
    Task<CosObjectHead?> HeadObjectAsync(string key);

    /// <summary>按前缀列举（maxKeys 上限，内部自动翻页聚合）。delimiter='/' 时 CommonPrefixes 给出子目录前缀。</summary>
    Task<CosListResult> ListAsync(string prefix, string? delimiter, int maxKeys);

    /// <summary>删除单个对象；不存在不抛。</summary>
    Task DeleteObjectAsync(string key);

    /// <summary>删除前缀下全部对象，返回删除的对象数。</summary>
    Task<int> DeletePrefixAsync(string prefix);

    /// <summary>服务端拷贝（不经本机流量）。</summary>
    Task CopyObjectAsync(string sourceKey, string destKey);
}

/// <summary>COSXML 实现的 ICosStorage。</summary>
public sealed class CosStorageService : ICosStorage
{
    /// <summary>单次 PutObject 的长度上限（COS 限制，更大的需分片上传——本设计明确不做）。</summary>
    private const long PutObjectMaxBytes = 5L * 1024 * 1024 * 1024;

    /// <summary>GetObject 落盘的临时目录（COSXML 的 Get 只支持下载到本地文件）。</summary>
    private static readonly string TempDir = Path.Combine(Path.GetTempPath(), "QQCPA_CosCache");

    private readonly CosXmlServer _cos;
    private readonly string _bucket;
    private readonly string _region;
    private readonly string _appid;

    public CosStorageService(string bucket, string region, string secretId, string secretKey)
    {
        if (string.IsNullOrEmpty(bucket) || string.IsNullOrEmpty(region) ||
            string.IsNullOrEmpty(secretId) || string.IsNullOrEmpty(secretKey))
            throw new ArgumentException("COS 配置不完整（Bucket/Region/SecretId/SecretKey 均必填）");

        _bucket = bucket;
        _region = region;
        // 桶名形如 qqcpa-1253429497，appid 取尾段（CopySourceStruct 需要）
        _appid = bucket.Substring(bucket.LastIndexOf('-') + 1);

        var config = new CosXmlConfig.Builder()
            .SetRegion(region)
            .IsHttps(true)
            .Build();
        _cos = new CosXmlServer(config, new DefaultQCloudCredentialProvider(secretId, secretKey, 600));
    }

    public async Task PutObjectAsync(string key, Stream content)
    {
        if (content.CanSeek && content.Length > PutObjectMaxBytes)
            throw new InvalidOperationException($"单文件超过 5GB（{content.Length} 字节），COS 单次上传上限，已拒绝");

        // 空内容（如 mkdir 的 0 字节标记对象）：SDK 的流重载会以 "stream invalid" 拒绝，改走 byte[] 重载
        var result = await Task.Run(() =>
            content.CanSeek && content.Length == 0
                ? _cos.PutObject(new PutObjectRequest(_bucket, key, Array.Empty<byte>()))
                : _cos.PutObject(new PutObjectRequest(_bucket, key, content)));
        if (result.httpCode is not (>= 200 and < 300))
            throw new IOException($"COS PutObject {key} 失败: HTTP {result.httpCode}");
    }

    public async Task<Stream?> GetObjectAsync(string key)
    {
        var path = await DownloadToTempAsync(key, rangeFirst: null, rangeLast: null);
        return path is null ? null : TempFileStream.Open(path);
    }

    public async Task<Stream?> GetObjectRangeAsync(string key, long first, long last)
    {
        var path = await DownloadToTempAsync(key, first, last);
        return path is null ? null : TempFileStream.Open(path);
    }

    public async Task<CosObjectHead?> HeadObjectAsync(string key)
    {
        // 注意：COSXML 的 HeadObject 对 404 不抛异常，返回 httpCode=404 的空结果
        var result = await Task.Run(() => _cos.HeadObject(new HeadObjectRequest(_bucket, key)));
        if (result.httpCode == 404) return null;
        if (result.httpCode is >= 200 and < 300)
        {
            var mtime = DateTime.TryParse(result.lastModified,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                out var dt) ? dt : default;
            return new CosObjectHead(result.size, mtime);
        }
        throw new IOException($"COS HeadObject {key} 失败: HTTP {result.httpCode}");
    }

    public async Task<CosListResult> ListAsync(string prefix, string? delimiter, int maxKeys)
    {
        var items = new List<CosListItem>();
        var prefixes = new HashSet<string>(StringComparer.Ordinal);
        var marker = (string?)null;
        bool truncated;

        do
        {
            var request = new GetBucketRequest(_bucket);
            request.SetPrefix(prefix);
            if (delimiter is not null) request.SetDelimiter(delimiter);
            request.SetMaxKeys(Math.Min(maxKeys, 1000).ToString());
            if (marker is not null) request.SetMarker(marker);

            var result = await Task.Run(() => _cos.GetBucket(request));
            var list = result.listBucket;

            if (list.contentsList is not null)
                foreach (var item in list.contentsList)
                {
                    var mtime = DateTime.TryParse(item.lastModified,
                        System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                        out var dt) ? dt : default;
                    items.Add(new CosListItem(item.key, item.size, mtime));
                }
            if (list.commonPrefixesList is not null)
                foreach (var p in list.commonPrefixesList)
                    prefixes.Add(p.prefix);

            truncated = list.isTruncated;
            marker = list.nextMarker;
        } while (truncated && items.Count + prefixes.Count < maxKeys);

        return new CosListResult(items, prefixes.ToList(), truncated);
    }

    public async Task DeleteObjectAsync(string key)
    {
        // SDK 对某些失败不抛异常，必须按 httpCode 判定；否则上层会把失败当成功（"已删除"但对象仍在）。
        // 删除不存在的键 COS 返回 204（2xx），仍是幂等成功。
        var result = await Task.Run(() => _cos.DeleteObject(new DeleteObjectRequest(_bucket, key)));
        if (result.httpCode is not (>= 200 and < 300))
            throw new IOException(
                $"COS DeleteObject {key} 失败: HTTP {result.httpCode} {result.httpMessage}");
    }

    public async Task<int> DeletePrefixAsync(string prefix)
    {
        var listed = await ListAsync(prefix, null, int.MaxValue);
        if (listed.Items.Count == 0) return 0;

        // COS 单次批量删除上限 1000。非 quiet 模式才会逐个返回 Deleted/Error，
        // 计数必须以响应中实际删除成功的对象为准（quiet 模式只回错误，无法计数）。
        var deleted = 0;
        foreach (var batch in listed.Items.Chunk(1000))
        {
            var request = new DeleteMultiObjectRequest(_bucket);
            request.SetObjectKeys(batch.Select(i => i.Key).ToList());
            request.SetDeleteQuiet(false);
            var result = await Task.Run(() => _cos.DeleteMultiObjects(request));
            if (result.httpCode is not (>= 200 and < 300))
                throw new IOException(
                    $"COS DeleteMultiObjects {prefix} 失败: HTTP {result.httpCode} {result.httpMessage}");

            var errors = result.deleteResult?.errorList;
            if (errors is { Count: > 0 })
                throw new IOException(
                    $"COS DeleteMultiObjects {prefix} 部分失败: {errors.Count} 个对象未删除" +
                    $"（首个: {errors[0].key} {errors[0].code} {errors[0].message}）");
            deleted += result.deleteResult?.deletedList?.Count ?? 0;
        }
        return deleted;
    }

    public async Task CopyObjectAsync(string sourceKey, string destKey)
    {
        var source = new CopySourceStruct(_appid, _bucket, _region, sourceKey);
        var request = new CopyObjectRequest(_bucket, destKey);
        request.SetCopySource(source);
        // 拷贝保留源对象元数据（大小校验依赖一致的 Content-Length）
        request.SetCopyMetaDataDirective(CosMetaDataDirective.Copy);
        var result = await Task.Run(() => _cos.CopyObject(request));
        // 与 PutObject 同一契约：SDK 对某些失败不抛异常，必须按 httpCode 判定，
        // 否则迁移工具会把失败记成 copied。
        if (result.httpCode is not (>= 200 and < 300))
            throw new IOException(
                $"COS CopyObject {sourceKey} → {destKey} 失败: HTTP {result.httpCode}");
    }

    /// <summary>下载（可带 Range）到临时文件。404（COSXML 不抛异常，靠 httpCode 判定）返回 null；
    /// 416（Range 完全超出）返回空文件路径。失败时清理临时文件。</summary>
    private async Task<string?> DownloadToTempAsync(string key, long? rangeFirst, long? rangeLast)
    {
        Directory.CreateDirectory(TempDir);
        var path = Path.Combine(TempDir, Guid.NewGuid().ToString("N"));
        var result = await Task.Run(() =>
        {
            var request = new GetObjectRequest(_bucket, key, TempDir, Path.GetFileName(path));
            if (rangeFirst is not null)
                request.SetRange(rangeFirst.Value, rangeLast ?? -1);
            return _cos.GetObject(request);
        });
        if (result.httpCode is 200 or 206)
            return path;
        if (result.httpCode == 404)
        {
            TryDeleteFile(path);
            return null;
        }
        if (result.httpCode == 416)
        {
            // Range 全部超出对象范围：按空内容处理
            File.Create(path).Dispose();
            return path;
        }
        TryDeleteFile(path);
        throw new IOException($"COS GetObject {key} 失败: HTTP {result.httpCode}");
    }

    private static void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* 尽力而为 */ }
    }
}

/// <summary>临时的文件流：Dispose 时把承载的临时文件一并删掉。</summary>
internal sealed class TempFileStream : FileStream
{
    private TempFileStream(string path) : base(path, FileMode.Open, FileAccess.Read, FileShare.Read,
        81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous)
    { }

    public static TempFileStream Open(string path) => new(path);
}
