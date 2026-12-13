using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QQCPA.FileServer;

namespace QQCPA.UITests;

/// <summary>内存版 ICosStorage：只实现 CosBlobSink 用到的 Put/Head/Get/List/Delete/Copy 语义。</summary>
public sealed class FakeCosStorage : ICosStorage
{
    private readonly ConcurrentDictionary<string, byte[]> _objects = new(StringComparer.Ordinal);

    public bool Contains(string key) => _objects.ContainsKey(key);

    public byte[]? Get(string key) => _objects.TryGetValue(key, out var bytes) ? bytes : null;

    public async Task PutObjectAsync(string key, Stream content)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer);
        _objects[key] = buffer.ToArray();
    }

    public Task<Stream?> GetObjectAsync(string key)
    {
        if (!_objects.TryGetValue(key, out var bytes)) return Task.FromResult<Stream?>(null);
        return Task.FromResult<Stream?>(new MemoryStream(bytes, writable: false));
    }

    public Task<Stream?> GetObjectRangeAsync(string key, long first, long last)
    {
        if (!_objects.TryGetValue(key, out var bytes)) return Task.FromResult<Stream?>(null);
        if (first >= bytes.Length) return Task.FromResult<Stream?>(new MemoryStream(Array.Empty<byte>()));
        var end = last < 0 || last >= bytes.Length ? bytes.Length - 1 : (int)last;
        var slice = bytes[(int)first..(end + 1)];
        return Task.FromResult<Stream?>(new MemoryStream(slice, writable: false));
    }

    public Task<CosObjectHead?> HeadObjectAsync(string key)
        => Task.FromResult(_objects.TryGetValue(key, out var bytes)
            ? new CosObjectHead(bytes.Length, DateTime.UtcNow)
            : null);

    public Task<CosListResult> ListAsync(string prefix, string? delimiter, int maxKeys)
    {
        var items = _objects
            .Where(kv => kv.Key.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Take(maxKeys)
            .Select(kv => new CosListItem(kv.Key, kv.Value.Length, DateTime.UtcNow))
            .ToList();
        return Task.FromResult(new CosListResult(items, Array.Empty<string>(), false));
    }

    public Task DeleteObjectAsync(string key)
    {
        _objects.TryRemove(key, out _);
        return Task.CompletedTask;
    }

    public Task<int> DeletePrefixAsync(string prefix)
    {
        var keys = _objects.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        foreach (var key in keys) _objects.TryRemove(key, out _);
        return Task.FromResult(keys.Count);
    }

    public async Task CopyObjectAsync(string sourceKey, string destKey)
    {
        var source = await GetObjectAsync(sourceKey);
        if (source is null) throw new IOException($"不存在: {sourceKey}");
        await using (source)
            await PutObjectAsync(destKey, source);
    }
}
