using System.Collections.Concurrent;
using System.IO;
using QQCPA.FileServer;

namespace QQCPA.CosMigrator;

/// <summary>
/// 把逻辑键写到 COS：实际键 = destPrefix + "/" + key（生产 destPrefix = "QQCPA"）。
/// 单次 PutObject 上限 5GB（COS 限制）；超过时明确失败，不静默跳过。
/// </summary>
public sealed class CosBlobSink : IBlobSink
{
    private readonly ICosStorage _cos;
    private readonly string _destPrefix;
    private readonly long _maxObjectBytes;
    private readonly ConcurrentDictionary<string, string> _claimed = new(StringComparer.Ordinal);

    public CosBlobSink(ICosStorage cos, string destPrefix = "QQCPA",
        long maxObjectBytes = 5L * 1024 * 1024 * 1024)
    {
        _cos = cos;
        _destPrefix = destPrefix.TrimEnd('/');
        _maxObjectBytes = maxObjectBytes;
    }

    /// <summary>KeyMapper 已输出含 `QQCPA/` 的完整逻辑键；此处只把该前缀替换为 destPrefix，
    /// 不能再拼一次（否则生产会写成 QQCPA/QQCPA/...）。相对键（同步/探针）直接加前缀。</summary>
    private string Key(string key)
        => key.StartsWith("QQCPA/", StringComparison.Ordinal)
            ? _destPrefix + key["QQCPA".Length..]
            : $"{_destPrefix}/{key}";

    public bool TryClaim(string key, out string? existingKey)
    {
        var full = Key(key);
        if (_claimed.TryAdd(full, key))
        {
            existingKey = null;
            return true;
        }
        existingKey = _claimed.TryGetValue(full, out var first) ? first : null;
        return false;
    }

    public async Task<bool> ExistsEqualAsync(string key, long size, CancellationToken ct)
    {
        var head = await _cos.HeadObjectAsync(Key(key));
        return head is not null && head.Size == size;
    }

    public async Task PutFileAsync(string key, string sourcePath, CancellationToken ct)
    {
        var length = new FileInfo(sourcePath).Length;
        if (length > _maxObjectBytes)
            throw new InvalidOperationException(
                $"文件超过 COS 单次上传上限（{length} > {_maxObjectBytes}）: {sourcePath}");

        await using var stream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read,
            FileShare.Read, 81920, FileOptions.Asynchronous);
        await _cos.PutObjectAsync(Key(key), stream);
    }

    public Task PutStreamAsync(string key, Stream content, CancellationToken ct)
        => _cos.PutObjectAsync(Key(key), content);

    public async Task CreateDirectoryAsync(string key, CancellationToken ct)
    {
        using var empty = new MemoryStream();
        await _cos.PutObjectAsync(Key(key) + "/", empty);
    }

    public bool SupportsMove => false;

    public Task MoveFileAsync(string key, string sourcePath, CancellationToken ct)
        => throw new NotSupportedException("COS 目标不支持移动，请使用复制");
}
