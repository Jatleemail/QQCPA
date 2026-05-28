using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Models;

[Table("Cust_ConnectionPerson")]
public partial class CustConnectionPerson
{
    [Key]
    [Column("ID")]
    public int Id { get; set; }

    [Required]
    [StringLength(20)]
    public string Name { get; set; }

    [Column("CustID")]
    public int CustId { get; set; }

    [StringLength(30)]
    public string EnglishName { get; set; }

    [StringLength(1)]
    public string Sex { get; set; }

    [StringLength(200)]
    public string Address { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? Birthday { get; set; }

    [StringLength(50)]
    public string Department { get; set; }

    [StringLength(50)]
    public string Post { get; set; }

    [StringLength(30)]
    public string OfficePhone { get; set; }

    [StringLength(20)]
    public string Cellphone { get; set; }

    [Column("MSN")]
    [StringLength(50)]
    public string Msn { get; set; }

    [Column("QQ")]
    [StringLength(20)]
    public string Qq { get; set; }

    [StringLength(50)]
    public string Email { get; set; }

    [StringLength(500)]
    public string Des { get; set; }

    [Column(TypeName = "smalldatetime")]
    public DateTime? CreateTime { get; set; }

    [Column("CreateUserID")]
    public int? CreateUserId { get; set; }

    [ForeignKey("CustId")]
    [InverseProperty("CustConnectionPeople")]
    public virtual CustOrganization Cust { get; set; }
}
