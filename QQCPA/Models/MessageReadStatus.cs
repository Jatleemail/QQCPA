using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Keyless]
[Table("MessageReadStatus")]
public partial class MessageReadStatus
{
    [Column("MessageReadStatusID")]
    public int MessageReadStatusId { get; set; }

    [Column("MessageID")]
    public int? MessageId { get; set; }

    /// <summary>
    /// 其实就是项目ID，ProjectID
    /// </summary>
    public int? GroupId { get; set; }

    public int? UserId { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? ReadAtTime { get; set; }
}
