
namespace SageLightApplication.Web.Models
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.ComponentModel.DataAnnotations;
    using System.Data.Objects.DataClasses;
    using System.Linq;
    using System.ServiceModel.DomainServices.Hosting;
    using System.ServiceModel.DomainServices.Server;


    // MetadataTypeAttribute 将 Proj_BaseInfoMetadata 标识为类
    //，以携带 Proj_BaseInfo 类的其他元数据。
    [MetadataTypeAttribute(typeof(Proj_BaseInfo.Proj_BaseInfoMetadata))]
    public partial class Proj_BaseInfo
    {

        // 通过此类可将自定义特性附加到
        //Proj_BaseInfo 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Proj_BaseInfoMetadata
        {

            // 元数据类不会实例化。
            private Proj_BaseInfoMetadata()
            {
            }
            [Display(Name = "年度", Description = "不能为空值")]
            [Required(ErrorMessage = "年度选项不能为空值")]
            public string Annual { get; set; }

            public string AssistantUserIDs { get; set; }
            //[Display(Name = "开始日期", Description = "不能为空值")]
            //[Required(ErrorMessage = "开始日期不能为空值")]
            public Nullable<DateTime> BeginTime { get; set; }

            public Nullable<int> ChannelID { get; set; }

            public Nullable<DateTime> CompleteTime { get; set; }
            [Display(Name = "合同", Description = "不能为空值")]
            [Required(ErrorMessage = "合同选项不能为空值")]
            public int ContractID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public string CustomerIDs { get; set; }

            public Nullable<DateTime> FinishTime { get; set; }

            public string Description { get; set; }
            [Display(Name = "服务机构", Description = "不能为空值")]
            [Required(ErrorMessage = "机构选项不能为空值")]
            public byte InstitutionID { get; set; }
            [Display(Name = "名称", Description = "不能为空值")]
            [Required(ErrorMessage = "名称不能为空值")]
            public string Name { get; set; }
            //[Display(Name = "部门", Description = "不能为空值")]
            //[Required(ErrorMessage = "部门选项不能为空值")]
            public string OrganizationID { get; set; }

            public Nullable<int> PMUserID { get; set; }

            public EntityCollection<Proj_ReportInfo> Proj_ReportInfo { get; set; }

            public int ProjectID { get; set; }
            [Display(Name = "文号", Description = "不能为空值")]
            [Required(ErrorMessage = "文号选项不能为空值")]
            public Int16 ReferenceID { get; set; }
            //[Display(Name = "业务人员员", Description = "不能为空值")]
            //[Required(ErrorMessage = "业务人员员选项不能为空值")]
            public Nullable<int> SalesUserID { get; set; }

            public string SequenceNumber { get; set; }
            [Display(Name = "服务类型", Description = "不能为空值")]
            [Required(ErrorMessage = "服务类型选项不能为空值")]
            public int ServiceTypeID { get; set; }

            public Int16 Status { get; set; }

            public string TransationGUID { get; set; }

            public Nullable<Int16> WorkMethod { get; set; }

            public Nullable<int> BBSFormID { get; set; }
            public Nullable<bool> IsPerformance { get; set; }

            public Nullable<DateTime> OutBeginDate { get; set; }
            public Nullable<DateTime> OutEndDate { get; set; }
            public Nullable<DateTime> WorkEndDate { get; set; }

        }
    }

    // The MetadataTypeAttribute identifies Proj_ModifyReportLogMetadata as the class
    // that carries additional metadata for the Proj_ModifyReportLog class.
    [MetadataTypeAttribute(typeof(Proj_ModifyReportLog.Proj_ModifyReportLogMetadata))]
    public partial class Proj_ModifyReportLog
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_ModifyReportLog class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Proj_ModifyReportLogMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Proj_ModifyReportLogMetadata()
            {
            }

            public Nullable<DateTime> AlterTime { get; set; }

            public string AlterUserID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public string DocPath { get; set; }

            public string Reason { get; set; }

            public int ReportID { get; set; }

            public int ReportLogID { get; set; }

            public string ReturnInfo { get; set; }

            public string XDLJ { get; set; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_NumberRuleMetadata as the class
    // that carries additional metadata for the Proj_NumberRule class.
    [MetadataTypeAttribute(typeof(Proj_NumberRule.Proj_NumberRuleMetadata))]
    public partial class Proj_NumberRule
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_NumberRule class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Proj_NumberRuleMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Proj_NumberRuleMetadata()
            {
            }
            public int NumberRoleID { get; set; }
            public Int16 ReferenceID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public string CreateUserID { get; set; }

            public string InitialNumber { get; set; }

            public int InstitutionID { get; set; }

            public int ServiceTypeID { get; set; }

            public string MarkName { get; set; }

            public string SequenceNumber { get; set; }

            public string ReserveNumber { get; set; }

            public string Annual { get; set; }

            public string Expression { get; set; }

            public Nullable<int> Sort { get; set; }

            public Nullable<byte> DigitCapacity { get; set; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_ReportInfoMetadata as the class
    // that carries additional metadata for the Proj_ReportInfo class.
    [MetadataTypeAttribute(typeof(Proj_ReportInfo.Proj_ReportInfoMetadata))]
    public partial class Proj_ReportInfo
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_ReportInfo class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Proj_ReportInfoMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Proj_ReportInfoMetadata()
            {
            }

            public string AccountantLeader { get; set; }

            public Nullable<DateTime> BeginTime { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public Nullable<DateTime> EndTime { get; set; }

            public string Leader { get; set; }

            public string Opinion { get; set; }

            public string PreventMark { get; set; }

            public Proj_BaseInfo Proj_BaseInfo { get; set; }

            public EntityCollection<Proj_SignReport> Proj_SignReport { get; set; }

            public int ProjectID { get; set; }

            public int ReportID { get; set; }

            public Nullable<int> ReportNum { get; set; }

            public Nullable<DateTime> ReportTime { get; set; }

            public Nullable<Int16> ReportType { get; set; }

            public Nullable<Int16> Service { get; set; }

            public Nullable<int> ServiceCampanyID { get; set; }

            public string ServiceContent { get; set; }

            public Nullable<DateTime> SignTime { get; set; }

            public Nullable<DateTime> SignTime2 { get; set; }

            public string SunReportNumber { get; set; }

            public Nullable<int> SunServiceTypeID { get; set; }

            public string TakenPerson { get; set; }

            public Nullable<DateTime> TakenTime { get; set; }

            public Nullable<Int16> TakenType { get; set; }

            public string TransationGUID { get; set; }

            public Nullable<short> Status { get; set; }

        }
    }

    // The MetadataTypeAttribute identifies Proj_SignReportMetadata as the class
    // that carries additional metadata for the Proj_SignReport class.
    [MetadataTypeAttribute(typeof(Proj_SignReport.Proj_SignReportMetadata))]
    public partial class Proj_SignReport
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_SignReport class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Proj_SignReportMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Proj_SignReportMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public string Opinion { get; set; }

            public Proj_ReportInfo Proj_ReportInfo { get; set; }

            public int ReportID { get; set; }

            public Nullable<DateTime> SignTime { get; set; }

            public int SignReportID { get; set; }

            [Display(Name = "修改名称", Description = "不能为空值")]
            [Required(ErrorMessage = "修改名称不能为空值")]
            public string Title { get; set; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(Proj_WorkPlan.Proj_WorkPlanMetadata))]
    public partial class Proj_WorkPlan
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_WorkPlan class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Proj_WorkPlanMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Proj_WorkPlanMetadata()
            {
            }

            public Nullable<DateTime> BeginTime { get; set; }

            public string Des { get; set; }

            public Nullable<DateTime> EndTime { get; set; }

            public string PlanType { get; set; }

            public int ProjectID { get; set; }

            public string ProjectName { get; set; }

            public string Title { get; set; }

            public int UserID { get; set; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetProjectListByCondition_Result.spGetProjectListByCondition_ResultMetadata))]
    public partial class spGetProjectListByCondition_Result
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_WorkPlan class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class spGetProjectListByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetProjectListByCondition_ResultMetadata()
            {
            }

            [Key]
            public int ProjectID { get; set; }

            public string Name { get; set; }

            public string Number { get; set; }

            public Int16 InstitutionID { get; set; }

            public int ServiceTypeID { get; set; }

            public Int16 Status { get; set; }

            public string OrganizationID { get; set; }

            public int ChannelID { get; set; }

            public int SalesUserID { get; set; }
            public int PMUserID { get; set; }
            public int AssistantUserIDs { get; set; }
            public string CustomerIDs { get; set; }

            public Nullable<DateTime> CompleteTime { get; set; }
            public Nullable<DateTime> BeginTime { get; set; }
            public Nullable<DateTime> FinishTime { get; set; }

            public string TransationGUID { get; set; }
            public string BBSFormID { get; set; }
            public string ContractName{ get; set; }
            public string OrganizationName{ get; set; }
            public string StatusName{ get; set; }
            public string ChannelName{ get; set; }
            public string SalesName{ get; set; }
            public string CustName { get; set; }
            public int IsEditor { get; set; }
        } 
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetProjectBaseInfo_Result.spGetProjectBaseInfos_ResultMetadata))]
    public partial class spGetProjectBaseInfo_Result
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_WorkPlan class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class spGetProjectBaseInfos_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetProjectBaseInfos_ResultMetadata()
            {
            }
            [Key]
            public int ProjectID { get; set; }
            public string Number { get; set; }
            public string Name { get; set; }
            public byte InstitutionID { get; set; }
            public int ServiceTypeID { get; set; }
            public Int16 Status { get; set; }
            public string OrganizationID { get; set; }
            public Nullable<int> ChannelID { get; set; }
            public Nullable<int> SalesUserID { get; set; }
            public Nullable<int> PMUserID { get; set; }
            public string CustomerIDs { get; set; }
            public Nullable<DateTime> CompleteTime { get; set; }
            public Nullable<int> CreateUserID { set; get; }
            public string TransationGUID { get; set; }
            public Nullable<int> BBSFormID { get; set; }
            public string Annual { set; get; }
            public string AssistantUserIDs { set; get; }
            public int ContractID { set; get; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetProjectByContractID_Result.spGetProjectBaseInfoByContractID_ResultMetadata))]
    public partial class spGetProjectByContractID_Result
    {

        // This class allows you to attach custom attributes to properties
        // of the Proj_WorkPlan class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class spGetProjectBaseInfoByContractID_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetProjectBaseInfoByContractID_ResultMetadata()
            {
            }
            [Key]
            public int ProjectID { get; set; }
            public string Number { get; set; }
            public string Name { get; set; }
            public byte InstitutionID { get; set; }
            public int ServiceTypeID { get; set; }
            public Int16 Status { get; set; }
            public string OrganizationID { get; set; }
            public Nullable<int> ChannelID { get; set; }
            public Nullable<int> SalesUserID { get; set; }
            public Nullable<int> PMUserID { get; set; }
            public string CustomerIDs { get; set; }
            public Nullable<DateTime> CompleteTime { get; set; }
            public Nullable<int> CreateUserID { set; get; }
            public string TransationGUID { get; set; }
            public Nullable<int> BBSFormID { get; set; }
            public string Annual { set; get; }
            public string AssistantUserIDs { set; get; }
            public int ContractID { set; get; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetSearchProjectItemsCount_Result.spGetSearchProjectItemsCount_ResultMetadata))]
    public partial class spGetSearchProjectItemsCount_Result
    {
        internal sealed class spGetSearchProjectItemsCount_ResultMetadata
        {
            private Nullable<int> Total { get; set; }
        }
    }

    #region 项目相关视图对象
    [MetadataTypeAttribute(typeof(viewProjectInfo.viewProjectInfoMetadata))]
    public partial class viewProjectInfo
    {

        // This class allows you to attach custom attributes to properties
        // of the viewProjectInfo class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class viewProjectInfoMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private viewProjectInfoMetadata()
            {
            }

            public string ProjectNumber { get; set; }

            public int ProjectID { get; set; }

            public string ProjectName { get; set; }
            public string ProjectStatus { get; set; }
            public int Status { get; set; }
            public int ContractID { set; get; }
        }
    }
    #endregion
}
