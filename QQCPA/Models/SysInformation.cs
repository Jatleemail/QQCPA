using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Sys_Information")]
public partial class SysInformation
{
    [Key]
    [Column("InformationID")]
    public int InformationId { get; set; }

    public string Title { get; set; }

    public string Information { get; set; }

    [StringLength(2000)]
    [Unicode(false)]
    public string ToUser { get; set; }

    [Column("InstitutionID")]
    public byte? InstitutionId { get; set; }

    public string Uri { get; set; }

    [Column("SendSMS")]
    public bool? SendSms { get; set; }

    public bool? SendEmail { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    public bool? IsNotice { get; set; }

    [InverseProperty("Information")]
    public virtual ICollection<SysInformationDetail> SysInformationDetails { get; set; } = new List<SysInformationDetail>();
}
