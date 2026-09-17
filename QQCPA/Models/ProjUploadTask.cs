using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace QQCPA.Models;

/// <summary>
/// 文件夹上传任务（跨应用重启的断点续传）。
/// 「哪些文件已完成」不存本表，而是每轮由服务端文件存在性派生（见 ChatUploadManager）——
/// 单一真相源、无状态漂移、天然幂等。
/// </summary>
[Table("Proj_UploadTask")]
public partial class ProjUploadTask
{
    [Key]
    [Column("UploadTaskID")]
    public int UploadTaskId { get; set; }

    /// <summary>即群组 GroupID</summary>
    [Column("ProjectID")]
    public int ProjectId { get; set; }

    /// <summary>发起人：只有本人能续传/暂停/取消</summary>
    [Column("SenderID")]
    public int SenderId { get; set; }

    /// <summary>相对路径前缀，如 AnimeProductionStudio</summary>
    [StringLength(200)]
    public string FolderName { get; set; }

    /// <summary>本地绝对路径（续传靠它重新枚举）</summary>
    [StringLength(500)]
    public string SourcePath { get; set; }

    /// <summary>0待传 1上传中 2暂停 3完成 4失败 5取消</summary>
    public int Status { get; set; }

    /// <summary>任务域：0=聊天文件夹（完成时写 MessageType=2 消息）1=文件管理文件夹（不写消息）。
    /// 见 spec 2026-09-16 §5.2。</summary>
    public int TaskType { get; set; }

    public int? TotalFiles { get; set; }

    public long? TotalBytes { get; set; }

    /// <summary>已完成文件数（由服务端存在性派生，不累加）</summary>
    public int? DoneFiles { get; set; }

    public long? DoneBytes { get; set; }

    /// <summary>连续零进展轮数</summary>
    public int? FailCount { get; set; }

    [StringLength(1000)]
    public string LastError { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime CreateTime { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? UpdateTime { get; set; }
}
