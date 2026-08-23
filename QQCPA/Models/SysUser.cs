using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Sys_User")]
public partial class SysUser
{
    [Key]
    [Column("UserID")]
    public int UserId { get; set; }

    [Required]
    [Column("UserGUID")]
    [StringLength(50)]
    public string UserGuid { get; set; }

    [Required]
    [StringLength(50)]
    public string LoginName { get; set; }

    [Required]
    [StringLength(50)]
    public string Name { get; set; }

    [Required]
    [StringLength(20)]
    public string Sex { get; set; }

    [StringLength(20)]
    public string FamilyRegister { get; set; }

    [Column(TypeName = "datetime")]
    public DateTime? Birthday { get; set; }

    [StringLength(20)]
    public string Education { get; set; }

    [StringLength(20)]
    public string TopDegree { get; set; }

    [StringLength(50)]
    public string Profession { get; set; }

    [Column("OrganizationID")]
    [StringLength(30)]
    public string OrganizationId { get; set; }

    [StringLength(20)]
    public string Level { get; set; }

    [StringLength(20)]
    public string Position { get; set; }

    [StringLength(20)]
    public string Qualification { get; set; }

    [StringLength(200)]
    public string Address { get; set; }

    [StringLength(30)]
    public string Phone { get; set; }

    [StringLength(20)]
    public string CellPhone { get; set; }

    [StringLength(100)]
    public string Email { get; set; }

    [Column("MSN")]
    [StringLength(100)]
    public string Msn { get; set; }

    [Column("QQ")]
    [StringLength(100)]
    public string Qq { get; set; }

    public short Status { get; set; }

    [StringLength(500)]
    public string Description { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? ModifyTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [Required]
    [StringLength(100)]
    public string EncryptPassword { get; set; }

    [StringLength(30)]
    public string GraduateSchool { get; set; }

    [StringLength(50)]
    public string Professional { get; set; }

    [StringLength(10)]
    public string EmergencyPerson { get; set; }

    [StringLength(20)]
    public string EmergencyPhone { get; set; }

    /// <summary>
    /// 新增，记录是否上线
    /// </summary>
    [NotMapped]
    public bool? IsOnline { get; set; }

    [Column(TypeName = "image")]
    [NotMapped]
    public byte[] UserAvatar { get; set; }

    [InverseProperty("User")]
    public virtual ICollection<PersDailyReport> PersDailyReports { get; set; } = new List<PersDailyReport>();

    [InverseProperty("User")]
    public virtual ICollection<PersEmployInfo> PersEmployInfos { get; set; } = new List<PersEmployInfo>();

    [InverseProperty("User")]
    public virtual ICollection<PersPositionChange> PersPositionChanges { get; set; } = new List<PersPositionChange>();

    [InverseProperty("Receiver")]
    public virtual ICollection<ProjChatMessage> ProjChatMessageReceivers { get; set; } = new List<ProjChatMessage>();

    [InverseProperty("Sender")]
    public virtual ICollection<ProjChatMessage> ProjChatMessageSenders { get; set; } = new List<ProjChatMessage>();

    [InverseProperty("User")]
    public virtual ICollection<ProjGroupMember> ProjGroupMembers { get; set; } = new List<ProjGroupMember>();

    [InverseProperty("User")]
    public virtual ICollection<ProjMessageReadStatus> ProjMessageReadStatuses { get; set; } = new List<ProjMessageReadStatus>();

    [InverseProperty("User")]
    public virtual ICollection<SysUserRole> SysUserRoles { get; set; } = new List<SysUserRole>();
}
