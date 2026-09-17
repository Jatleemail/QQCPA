using QQCPA.Helpers;

namespace QQCPA.Services;

/// <summary>任务状态：与 Proj_UploadTask.Status 一一对应。</summary>
public enum UploadTaskStatus
{
    Pending = 0,
    Uploading = 1,
    Paused = 2,
    Completed = 3,
    Failed = 4,
    Canceled = 5
}

/// <summary>任务域：决定完成时是否写聊天消息与面板过滤（spec 2026-09-16 §7）。</summary>
public enum UploadTaskDomain
{
    Chat = 0,
    ProjectFiles = 1
}

/// <summary>上传任务的只读快照（UI 渲染用，不暴露 EF 实体）。</summary>
/// <param name="SenderId">发起人：进度与控制权仅归本人（spec §2 仅上传者可见 / §3.2）</param>
/// <param name="Percent">(doneBytes + 当前文件已传字节) / totalBytes，已裁剪到 [0,1]</param>
/// <param name="NetworkDown">网络不可用导致任务停靠等待恢复</param>
public sealed record UploadTaskSnapshot(
    int TaskId,
    int ProjectId,
    int SenderId,
    string FolderName,
    string SourcePath,
    UploadTaskStatus Status,
    int TotalFiles,
    long TotalBytes,
    int DoneFiles,
    long DoneBytes,
    double Percent,
    string? LastError,
    bool NetworkDown,
    UploadTaskDomain Domain = UploadTaskDomain.Chat)
{
    public bool IsTerminal => Status is UploadTaskStatus.Completed or UploadTaskStatus.Failed or UploadTaskStatus.Canceled;

    /// <summary>进度区文案：AnimeProductionStudio · 173/694 个文件 · 5.7/23.1 MB (25%)</summary>
    public string DisplayText => Status switch
    {
        UploadTaskStatus.Failed => $"上传失败：{LastError}",
        UploadTaskStatus.Completed => $"{FolderName} · 已完成 {DoneFiles}/{TotalFiles} 个文件 · {SizeText.Format(DoneBytes)}",
        UploadTaskStatus.Paused => $"{FolderName} · 已暂停 · {DoneFiles}/{TotalFiles} 个文件 · {SizeText.Format(DoneBytes)}/{SizeText.Format(TotalBytes)} ({Percent:P0})",
        UploadTaskStatus.Canceled => $"{FolderName} · 已取消",
        _ when NetworkDown => $"{FolderName} · 网络中断，等待恢复…",
        _ => $"{FolderName} · {DoneFiles}/{TotalFiles} 个文件 · {SizeText.Format(DoneBytes)}/{SizeText.Format(TotalBytes)} ({Percent:P0})"
    };

    /// <summary>进度条取值（0–100）。</summary>
    public double Percent100 => Percent * 100;
}
