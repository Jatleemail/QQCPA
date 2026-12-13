using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace QQCPA.FileServer;

/// <summary>
/// 下载端点的共享实现：Cos 与 Local 两个后端都通过同一组委托提供长度与读取流。
/// 支持单区间 Range（断点续传依赖）：200 全量 / 206 区间 / 416 起点越界 / 404 不存在。
/// 仅接受 "bytes=a-b"（a&lt;=b）与 "bytes=a-"；格式非法、多区间或后缀区间按 200 全量处理
/// （RFC 允许服务器忽略 Range；客户端对 200 走截断重写，不会写坏文件）。
/// </summary>
public static class FileDownloadResponder
{
    public static async Task<IResult> SendAsync(HttpContext ctx, string rel,
        Func<Task<long?>> getSize,
        Func<Task<CosOpenReadResult?>> openFull,
        Func<long, long, Task<CosOpenReadResult?>> openRange)
    {
        long length, start = 0, end;
        var hasRange = TryParseSingleRange(ctx.Request.Headers.Range.ToString(), out var from, out var to);
        CosOpenReadResult? opened;

        if (hasRange)
        {
            // 先取真实长度：416 判定与 Content-Range 的 "/len" 都需要它。
            var size = await getSize();
            if (size is null) return Results.NotFound();
            length = size.Value;

            if (from >= length)
            {
                ctx.Response.StatusCode = StatusCodes.Status416RangeNotSatisfiable;
                ctx.Response.Headers.ContentRange = $"bytes */{length}";
                return Results.Empty;
            }

            start = from;
            end = to is null ? length - 1 : Math.Min(to.Value, length - 1);
            opened = await openRange(start, end);
        }
        else
        {
            opened = await openFull();
            if (opened is null) return Results.NotFound();
            length = opened.Length;
            end = length - 1;
        }
        if (opened is null) return Results.NotFound();

        var fileName = Path.GetFileName(rel);
        var disposition = new ContentDispositionHeaderValue("attachment");
        disposition.SetHttpFileName(fileName);

        ctx.Response.ContentType = "application/octet-stream";
        ctx.Response.Headers.ContentDisposition = disposition.ToString();
        ctx.Response.ContentLength = hasRange ? end - start + 1 : length;
        if (hasRange)
        {
            ctx.Response.StatusCode = StatusCodes.Status206PartialContent;
            ctx.Response.Headers.ContentRange = $"bytes {start}-{end}/{length}";
        }
        await using (opened.Stream)
            await CopyExactlyAsync(opened.Stream, ctx.Response.Body, hasRange ? end - start + 1 : length);
        return Results.Empty;
    }

    /// <summary>解析单区间 Range 头。仅接受 "bytes=a-b"（a&lt;=b）与 "bytes=a-"（到末尾）；
    /// 不含负数/后缀（"bytes=-n"）、多区间（含逗号）或其它单位。失败按「无 Range」处理（200 全量）。</summary>
    public static bool TryParseSingleRange(string? header, out long from, out long? to)
    {
        from = 0;
        to = null;
        const string prefix = "bytes=";
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return false;

        var spec = header[prefix.Length..].Trim();
        if (spec.Length == 0 || spec.Contains(',')) return false;

        var dash = spec.IndexOf('-');
        if (dash <= 0) return false;   // 无 "-" 或后缀区间（-n）不支持

        var fromStr = spec[..dash].Trim();
        var toStr = spec[(dash + 1)..].Trim();
        if (!long.TryParse(fromStr, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out from))
            return false;

        if (toStr.Length == 0) return true;   // bytes=a-
        if (!long.TryParse(toStr, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var parsed) || parsed < from)
            return false;

        to = parsed;
        return true;
    }

    /// <summary>只写请求的字节数：本地流定位到 first 后是完整文件流，不能直接 CopyToAsync。</summary>
    private static async Task CopyExactlyAsync(Stream source, Stream destination, long count)
    {
        var buffer = new byte[81920];
        var remaining = count;
        while (remaining > 0)
        {
            var toRead = (int)Math.Min(buffer.Length, remaining);
            var read = await source.ReadAsync(buffer.AsMemory(0, toRead));
            if (read == 0) break;
            await destination.WriteAsync(buffer.AsMemory(0, read));
            remaining -= read;
        }
    }
}
