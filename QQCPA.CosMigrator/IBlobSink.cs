using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace QQCPA.CosMigrator;

/// <summary>
/// 迁移/同步的目标写入端抽象：键是含 `QQCPA/` 的逻辑键。
/// Local 与 Cos 两个实现共享同一套键，保证两种部署形态的布局一致。
/// </summary>
public interface IBlobSink
{
    Task<bool> ExistsEqualAsync(string key, long size, CancellationToken ct);

    Task PutFileAsync(string key, string sourcePath, CancellationToken ct);

    Task PutStreamAsync(string key, Stream content, CancellationToken ct);

    /// <summary>创建目录/空目录标记：Local 建目录，COS 写 0 字节 `key/` 对象。</summary>
    Task CreateDirectoryAsync(string key, CancellationToken ct);

    /// <summary>
    /// 为一次写入认领目标键；本地大小写不敏感（同一路径不同大小写）或目标键重复时返回 false，
    /// 并通过 existingKey 给出先认领的键。调用方据此记 collision，避免静默覆盖。
    /// </summary>
    bool TryClaim(string key, out string? existingKey);

    bool SupportsMove { get; }

    /// <summary>Local：同卷移动或跨卷复制+校验+删源；COS 不支持。</summary>
    Task MoveFileAsync(string key, string sourcePath, CancellationToken ct);
}
