
namespace SageLightApplication.Web.Models
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.ComponentModel.DataAnnotations;
    using System.Linq;
    using System.ServiceModel.DomainServices.Hosting;
    using System.ServiceModel.DomainServices.Server;


    // MetadataTypeAttribute 将 Pers_DailyReportMetadata 标识为类
    //，以携带 Pers_DailyReport 类的其他元数据。
    [MetadataTypeAttribute(typeof(Pers_DailyReport.Pers_DailyReportMetadata))]
    public partial class Pers_DailyReport
    {

        // 通过此类可将自定义特性附加到
        //Pers_DailyReport 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Pers_DailyReportMetadata
        {

            // 元数据类不会实例化。
            private Pers_DailyReportMetadata()
            {
            }
            [Display(Name = "创建时间")]
            public Nullable<DateTime> CreateDateTime { get; set; }

            public int DailyReportID { get; set; }

            [Display(Name = "部门")]
            public string DepartmentID { get; set; }

            [Display(Name = "结束日期")]
            public Nullable<TimeSpan> EndTime { get; set; }

            [Display(Name = "回复内容")]
            public string Feedback { get; set; }

            [Display(Name = "内容")]
            public string ReportContent { get; set; }

            [Display(Name = "日期")]
            public Nullable<DateTime> ReportDate { get; set; }

            [Display(Name = "类型")]
            public string ReportType { get; set; }

            [Display(Name = "审核时间")]
            public Nullable<DateTime> ReviewDateTime { get; set; }

            [Display(Name = "已审核")]
            public Nullable<bool> ReviewFlag { get; set; }

            [Display(Name = "审核人")]
            public string ReviewUserID { get; set; }

            [Display(Name = "开始日期")]
            public Nullable<TimeSpan> StartTime { get; set; }

            public Sys_User Sys_User { get; set; }

            [Display(Name = "用户")]
            public int UserID { get; set; }
        }
    }
    // MetadataTypeAttribute 将 Pers_FileDictionaryMetadata 标识为类
    //，以携带 Sys_FileDictionary 类的其他元数据。
    [MetadataTypeAttribute(typeof(Pers_FileDictionary.Pers_FileDictionaryMetadata))]
    public partial class Pers_FileDictionary
    {

        // 通过此类可将自定义特性附加到
        //Sys_FileDictionary 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Pers_FileDictionaryMetadata
        {

            // 元数据类不会实例化。
            private Pers_FileDictionaryMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public int PersFileDictionaryID { get; set; }

            public string FileType { get; set; }

            public Nullable<bool> isHaveSun { get; set; }

            public Nullable<byte> Level { get; set; }

            public string Name { get; set; }

            public Nullable<int> ParentID { get; set; }

            public string Path { get; set; }

            public Nullable<short> Sort { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Pers_EmployInfoMetadata 标识为类
    //，以携带 Pers_EmployInfo 类的其他元数据。
    [MetadataTypeAttribute(typeof(Pers_EmployInfo.Pers_EmployInfoMetadata))]
    public partial class Pers_EmployInfo
    {

        // 通过此类可将自定义特性附加到
        //Pers_EmployInfo 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Pers_EmployInfoMetadata
        {

            // 元数据类不会实例化。
            private Pers_EmployInfoMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "部门")]
            public string DepartmentID { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            public int EmployID { get; set; }

            [Display(Name = "结束日期")]
            public Nullable<DateTime> EndTime { get; set; }

            [Display(Name = "雇佣时间")]
            public Nullable<DateTime> HireTime { get; set; }

            [Display(Name = "开始日期")]
            public Nullable<DateTime> StartTime { get; set; }

            public Sys_User Sys_User { get; set; }

            [Display(Name = "用户")]
            public Nullable<int> UserID { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Pers_PositionChangeMetadata 标识为类
    //，以携带 Pers_PositionChange 类的其他元数据。
    [MetadataTypeAttribute(typeof(Pers_PositionChange.Pers_PositionChangeMetadata))]
    public partial class Pers_PositionChange
    {

        // 通过此类可将自定义特性附加到
        //Pers_PositionChange 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Pers_PositionChangeMetadata
        {

            // 元数据类不会实例化。
            private Pers_PositionChangeMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "部门")]
            public string DepartmentID { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            public short PositionChangeID { get; set; }

            [Display(Name = "职位",Description="不能为空值")]
            [Required(ErrorMessage = "职位不能为空值")]
            public Nullable<short> PositionID { get; set; }

            [Display(Name = "审核说明")]
            public string ReviewDesc { get; set; }

            [Display(Name = "已审核")]
            public Nullable<bool> ReviewFlag { get; set; }

            [Display(Name = "审核时间")]
            public Nullable<DateTime> ReviewTime { get; set; }

            [Display(Name = "审核人")]
            public Nullable<int> ReviewUserID { get; set; }

            public Sys_User Sys_User { get; set; }

            [Display(Name = "用户")]
            public int UserID { get; set; }
        }
    }
}
