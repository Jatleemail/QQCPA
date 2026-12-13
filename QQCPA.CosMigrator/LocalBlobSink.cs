using System.Collections.Concurrent;
using System.IO;
using QQCPA.FileServer;

namespace QQCPA.CosMigrator;

/// <summary>把逻辑键写到 FileServer 的四个本地根；与 Local 模式的读取布局完全一致。</summary>
public sealed class LocalBlobSink : IBlobSink
{
    private readonly StorageRoots _roots;
    private readonly ConcurrentDictionary<string, string> _claimed =
        new(StringComparer.OrdinalIgnoreCase);

    public LocalBlobSink(StorageRoots roots) => _roots = roots;

    public bool TryClaim(string key, out string? existingKey)
    {
        var path = StoragePaths.ToLocalPath(key, _roots);
        if (_claimed.TryAdd(path, key))
        {
            existingKey = null;
            return true;
        }
        existingKey = _claimed.TryGetValue(path, out var first) ? first : null;
        return false;
    }

    public Task<bool> ExistsEqualAsync(string key, long size, CancellationToken ct)
    {
        var path = StoragePaths.ToLocalPath(key, _roots);
        return Task.FromResult(File.Exists(path) && new FileInfo(path).Length == size);
    }

    public Task PutFileAsync(string key, string sourcePath, CancellationToken ct)
    {
        var dest = StoragePaths.ToLocalPath(key, _roots);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(sourcePath, dest, overwrite: true);
        return Task.CompletedTask;
    }

    public async Task PutStreamAsync(string key, Stream content, CancellationToken ct)
    {
        var dest = StoragePaths.ToLocalPath(key, _roots);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        await using var file = new FileStream(dest, FileMode.Create, FileAccess.Write,
            FileShare.None, 81920, FileOptions.Asynchronous);
        await content.CopyToAsync(file, ct);
    }

    public Task CreateDirectoryAsync(string key, CancellationToken ct)
    {
        Directory.CreateDirectory(StoragePaths.ToLocalPath(key, _roots));
        return Task.CompletedTask;
    }

    public bool SupportsMove => true;

    public Task MoveFileAsync(string key, string sourcePath, CancellationToken ct)
    {
        var dest = StoragePaths.ToLocalPath(key, _roots);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

        if (string.Equals(Path.GetPathRoot(sourcePath), Path.GetPathRoot(dest),
                StringComparison.OrdinalIgnoreCase))
        {
            File.Move(sourcePath, dest, overwrite: true);
            return Task.CompletedTask;
        }

        // 跨卷：复制 → 校验长度 → 才删源；校验失败保留源。
        var length = new FileInfo(sourcePath).Length;
        File.Copy(sourcePath, dest, overwrite: true);
        if (new FileInfo(dest).Length != length)
            throw new IOException($"跨卷移动校验失败: {sourcePath} → {dest}");
        File.Delete(sourcePath);
        return Task.CompletedTask;
    }
}
