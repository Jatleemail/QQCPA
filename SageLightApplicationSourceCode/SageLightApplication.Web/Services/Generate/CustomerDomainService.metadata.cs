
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
    using SageLightApplication.Lib.Helper;

    // MetadataTypeAttribute 将 Cust_ChannelMetadata 标识为类
    //，以携带 Cust_Channel 类的其他元数据。
    [MetadataTypeAttribute(typeof(Cust_Channel.Cust_ChannelMetadata))]
    public partial class Cust_Channel
    {

        // 通过此类可将自定义特性附加到
        //Cust_Channel 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Cust_ChannelMetadata
        {

            // 元数据类不会实例化。
            private Cust_ChannelMetadata()
            {
            }

            public int ChannelID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public EntityCollection<Cust_Organization> Cust_Organization { get; set; }

            [Display(Name = "说明")]
            public string Des { get; set; }

            [Display(Name = "创建时间")]
            public Nullable<DateTime> FoundTime { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }

            [Display(Name = "组织形式")]
            public Nullable<short> OrganizationType { get; set; }

            [Display(Name = "角色")]
            public Nullable<short> Role { get; set; }

            [Display(Name = "业务人员")]
            public string Sales { get; set; }

            [Display(Name = "来源")]
            public Nullable<short> Source { get; set; }

            [Display(Name = "状态")]
            public Nullable<short> Status { get; set; }

            public string ReaderID;

            public string EditorID;
        }
    }

    // The MetadataTypeAttribute identifies Cust_ConnectionPersonMetadata as the class
    // that carries additional metadata for the Cust_ConnectionPerson class.
    [MetadataTypeAttribute(typeof(Cust_ConnectionPerson.Cust_ConnectionPersonMetadata))]
    public partial class Cust_ConnectionPerson
    {

        // This class allows you to attach custom attributes to properties
        // of the Cust_ConnectionPerson class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Cust_ConnectionPersonMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Cust_ConnectionPersonMetadata()
            {
            }


            [Display(Name = "出生年月")]
            [DataType(DataType.Date, ErrorMessage = "请输入正确的日期")]
            public Nullable<DateTime> Birthday { get; set; }

            [Display(Name = "手机号码", Description = "输入整数值")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的电话")]
            public string Cellphone { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public int CreateUserID { get; set; }

            public Cust_Organization Cust_Organization { get; set; }

            public int CustID { get; set; }

            //[Display(Name = "部门", Description = "不能为空值")]
            //[Required(ErrorMessage = "部门不能为空值")]

            public string Department { get; set; }

            [Display(Name = "地址")]
            public string Address { get; set; }
            [Display(Name = "说明")]
            public string Des { get; set; }

            [Display(Name = "电子邮箱", Description = "输入*@*.*格式的邮箱地址")]
            [CustomValidation(typeof(DataValidator), "IsEmailValid", ErrorMessage = "请输入正确的电子邮箱地址")]
            public string Email { get; set; }

            public string EnglishName { get; set; }

            public int ID { get; set; }

            public string MSN { get; set; }

            [Display(Name = "姓名", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }

            [Display(Name = "办公电话", Description = "输入整数值")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的电话")]
            [Required(ErrorMessage = "不能为空值")]
            public string OfficePhone { get; set; }

            //[Display(Name = "职务", Description = "不能为空值")]
            //[Required(ErrorMessage = "职务不能为空值")]
            public string Post { get; set; }

            public string QQ { get; set; }
            public string Sex { get; set; }
        }
    }

    // The MetadataTypeAttribute identifies Cust_ContractBaseInfoMetadata as the class
    // that carries additional metadata for the Cust_ContractBaseInfo class.
    [MetadataTypeAttribute(typeof(Contract_BaseInfo.Contract_BaseInfoMetadata))]
    public partial class Contract_BaseInfo
    {
        // This class allows you to attach custom attributes to properties
        // of the Cust_ContractBaseInfo class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        public sealed class Contract_BaseInfoMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Contract_BaseInfoMetadata()
            {
            }
            public Nullable<DateTime> BeginDate { get;set;}

            [Display(Name = "销售渠道", Description = "不能为空值")]
            [Required(ErrorMessage = "销售渠道不能为空值")]
            public int ChannelID { get; set; }

            public int ContractID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "客户", Description = "不能为空值")]
            [Required(ErrorMessage = "客户不能为空值")]
            public string Customers { get; set; }
            [Display(Name = "服务对象", Description = "不能为空值")]
            [Required(ErrorMessage = "服务对象不能为空值")]
            public string ServiceOrganization { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            public Nullable<DateTime> EndDate { get; set; }

            [Display(Name = "机构", Description = "不能为空值")]
            [Required(ErrorMessage = "机构不能为空值")]
            public string InstitutionID { get; set; }

            //[Display(Name = "名称", Description = "不能为空值")]
            //[CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            //[Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }
            [Display(Name = "业务人员", Description = "不能为空值")]
            [Required(ErrorMessage = "业务人员不能为空值")]
            public string SalesUserID { get; set; }
            [Display(Name = "状态", Description = "不能为空值")]
            [Required(ErrorMessage = "状态不能为空值")]
            public short Status { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }
            [Display(Name = "年度", Description = "不能为空值")]
            [Required(ErrorMessage = "年度不能为空值")]
            public string Annual { get; set; }
            public string SequenceNumber { get; set; }
            public Nullable<bool> IsSettlement { get; set; }
            public Nullable<bool> IsReturn { get; set; }
        }
    }
    // MetadataTypeAttribute 将 Contract_PayableMetadata 标识为类
    //，以携带 Contract_BaseInfo 类的其他元数据。
    [MetadataTypeAttribute(typeof(Contract_Payable.Contract_PayableMetadata))]
    public partial class Contract_Payable
    {

        // 通过此类可将自定义特性附加到
        //Fina_Payable 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Contract_PayableMetadata
        {

            // 元数据类不会实例化。
            private Contract_PayableMetadata()
            {
            }
            public int PayableID { get; set; }

            [Display(Name = "标题", Description = "不能为空")]
            [Required(ErrorMessage = "不能为空")]
            public string Title { get; set; }

            public Nullable<int> ContractID { get; set; }

            public Nullable<int> ProjectID { get; set; }

            public Nullable<short> AccountPayableType { get; set; }

            public Nullable<short> AccountPayableWay { get; set; }

            public Nullable<byte> InstitutionID { get; set; }

            [Display(Name = "金额", Description = "不能为空")]
            [Required(ErrorMessage = "金额不能为空")]
            public Nullable<decimal> Amount { get; set; }

            public string Description { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public string ReaderID { get; set; }

            public string EditorID { get; set; }
        }
    }

    // The MetadataTypeAttribute identifies Cust_ContractDetailInfoMetadata as the class
    // that carries additional metadata for the Cust_ContractDetailInfo class.
    [MetadataTypeAttribute(typeof(Contract_Receiveable.Contract_ReceiveableMetadata))]
    public partial class Contract_Receiveable
    {

        // This class allows you to attach custom attributes to properties
        // of the Cust_ContractDetailInfo class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Contract_ReceiveableMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Contract_ReceiveableMetadata()
            {
            }

            [Display(Name = "金额", Description = "请输入数字")]
            [Range(0, 922337203685477.5807, ErrorMessage = "数值范围不正确")]
            [Required(ErrorMessage = "金额不能为空值")]
            public decimal Amount { get; set; }

            public int ContractID { get; set; }
            [Display(Name = "项目", Description = "请选择项目")]
            [Required(ErrorMessage = "项目不能为空值")]
            public int ProjectID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            //public Contract_Receiveable Contract_Receiveable { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            public int ReceiveableID { get; set; }

            [Display(Name = "款项", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "应收款项不能为空值")]
            public string Title { get; set; }

            public Nullable<byte> InstitutionID { get; set; }

            public Nullable<short> ReceiveableType { get; set; }

            public string ReaderID { get; set; }

            public string EditorID { get; set; }
        }
    }


    // MetadataTypeAttribute 将 Cust_OrganizationMetadata 标识为类
    //，以携带 Cust_Organization 类的其他元数据。
    [MetadataTypeAttribute(typeof(Cust_Organization.Cust_OrganizationMetadata))]
    public partial class Cust_Organization
    {

        // 通过此类可将自定义特性附加到
        //Cust_Organization 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Cust_OrganizationMetadata
        {

            // 元数据类不会实例化。
            private Cust_OrganizationMetadata()
            {
            }
            [Display(Name = "地址")]
            public string Address { get; set; }

            [Display(Name = "经营内容")]
            public string BusinessDescription { get; set; }

            [Display(Name = "销售渠道", Description = "不能为空值")]
            [Required(ErrorMessage = "销售渠道不能为空值")]
            public Nullable<int> Channel { get; set; }

            [Display(Name = "负责部门", Description = "不能为空值")]
            [Required(ErrorMessage = "负责部门不能为空值")]
            public string OrganizationID { get; set; }

            [Display(Name = "客户类别", Description = "不能为空值")]
            [Required(ErrorMessage = "客户类别不能为空值")]
            public short CustomerCategory { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public EntityCollection<Cust_ConnectionPerson> Cust_ConnectionPerson { get; set; }

            public int CustID { get; set; }

            [Display(Name = "服务类型", Description = "不能为空值")]
            [Required(ErrorMessage = "服务类型不能为空值")]
            public Nullable<short> CustomerType { get; set; }

            [Display(Name = "成立时间")]
            public Nullable<DateTime> EstablishTime { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }

            [Display(Name = "组织形式")]
            public short OrganizationType { get; set; }

            [Display(Name = "业务人员", Description = "不能为空值")]
            [Required(ErrorMessage = "业务人员不能为空值")]
            public string Sales { get; set; }

            [Display(Name = "状态", Description = "不能为空值")]
            [Required(ErrorMessage = "状态不能为空值")]
            public short Status { get; set; }

            [Display(Name = "所属行业")]
            public short Trade { get; set; }

            [Display(Name = "邮编", Description = "输入整数值")]
            [CustomValidation(typeof(DataValidator), "IsZipCodeValid", ErrorMessage = "请输入正确的邮编")]
            public string Zipcode { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }
        }
    }

    [MetadataTypeAttribute(typeof(spGetCust_OrganizationByCondition_Result.spGetCust_OrganizationByCondition_ResultMetadata))]
    public partial class spGetCust_OrganizationByCondition_Result
    {
        internal sealed class spGetCust_OrganizationByCondition_ResultMetadata
        {
            #region 基元属性
            public string Address { get; set; }
            public string BusinessDescription { get; set; }
            public Nullable<int> Channel { get; set; }
            public string OrganizationID { get; set; }
            public short CustomerCategory { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public int CustID { get; set; }
            public Nullable<short> CustomerType { get; set; }
            public Nullable<DateTime> EstablishTime { get; set; }
            public string Name { get; set; }
            public short OrganizationType { get; set; }
            public string Sales { get; set; }
            public short Status { get; set; }
            public short Trade { get; set; }
            public string Zipcode { get; set; }
            public string Description { get; set; }
            public string ChannelName { get; set; }
            public string OrganizationName { get; set; }
            public string CustomerTypeName { get; set; }
            public string CustomerCategoryName { get; set; }
            public string TradeName { get; set; }
            public string StatusName { get; set; }
            public string OrganizationTypeName { get; set; }
            public string SalesName { get; set; }
            public Nullable<int> IsEditor { get; set; }
            #endregion
        }
    }
    [MetadataTypeAttribute(typeof(spGetSearchResultItemsCount_Result.spGetSearchResultItemsCount_ResultMetadata))]
    public partial class spGetSearchResultItemsCount_Result
    {
        internal sealed class spGetSearchResultItemsCount_ResultMetadata
        {
            private Nullable<int> Total { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetContract_BaseInfoByCondition_Result.spGetContract_BaseInfoByCondition_ResultMetadata))]
    public partial class spGetContract_BaseInfoByCondition_Result
    {
        internal sealed class spGetContract_BaseInfoByCondition_ResultMetadata
        {
            // Metadata classes are not meant to be instantiated.
            private spGetContract_BaseInfoByCondition_ResultMetadata()
            {
            }
            public Int32 ContractID { get; set; }
            public string Name { get; set; }
            public string InstitutionID { get; set; }
            public Int16 Status { get; set; }
            public Nullable<Int32> ChannelID { get; set; }
            public string SalesUserID { get; set; }
            public string Customers { get; set; }
            public string ServiceOrganization { get; set; }
            public Nullable<DateTime> BeginDate { get; set; }
            public Nullable<DateTime> EndDate { get; set; }
            public Nullable<DateTime> SignDate { get; set; }
            public string Description { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<Int32> CreateUserID { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }
            public string InstitutionName { get; set; }
            public string ChannelName { get; set; }
            public string StatusName { get; set; }
            public string SalesName { get; set; }
            public string CustName { get; set; }
            public string ServiceName { get; set; }
            public Nullable<int> IsEditor { get; set; }
            public Nullable<bool> IsSettlement { get; set; }
            public Nullable<bool> IsReturn { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetCust_ChannelByCondition_Result.spGetCust_ChannelByCondition_ResultMetadata))]
    public partial class spGetCust_ChannelByCondition_Result
    {
        internal sealed class spGetCust_ChannelByCondition_ResultMetadata
        {
            #region 基元属性
            public int ChannelID { get; set; }

            public string Name { get; set; }
            public int OrganizationType { get; set; }
            public Nullable<int> Source { get; set; }
            public Nullable<int> Status { get; set; }
            public string Sales { get; set; }
            public Nullable<DateTime> FoundTime { get; set; }
            public Nullable<int> Role { get; set; }
            public string Des { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }
            public string OrganizationTypeName { get; set; }
            public string SourceName { get; set; }
            public string StatusName { get; set; }
            public string SalesName { get; set; }
            public Nullable<int> IsEditor { get; set; }
            #endregion
        }
    }
    [MetadataTypeAttribute(typeof(spGetTable_Annuals_Result.spGetTable_Annuals_ResultMetadata))]
    public partial class spGetTable_Annuals_Result
    {
        internal sealed class spGetTable_Annuals_ResultMetadata
        {
            public string Annual { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetContract_ReceiveableByCondition_Result.spGetContract_ReceiveableByCondition_ResultMetadata))]
    public partial class spGetContract_ReceiveableByCondition_Result
    {
        internal sealed class spGetContract_ReceiveableByCondition_ResultMetadata
        {
            public decimal Amount { get; set; }
            public int ContractID { get; set; }
            public int ProjectID { get; set; }
            public string Description { get; set; }
            public int ReceiveableID { get; set; }
            public string Title { get; set; }
            public Nullable<byte> InstitutionID { get; set; }
            public Nullable<short> ReceiveableType { get; set; }
            public string ContractNumber { get; set; }
            public string InstitutionName { get; set; }
            public string ProjectNumber { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetContract_PayableByCondition_Result.spGetContract_PayableByCondition_ResultMetadata))]
    public partial class spGetContract_PayableByCondition_Result
    {
        internal sealed class spGetContract_PayableByCondition_ResultMetadata
        {
            public int PayableID { get; set; }
            public string Title { get; set; }
            public int ContractID { get; set; }
            public int ProjectID { get; set; }
            public Nullable<short> AccountPayableType { get; set; }
            public Nullable<short> AccountPayableWay { get; set; }
            public Nullable<byte> InstitutionID { get; set; }
            public decimal Amount { get; set; }
            public string Description { get; set; }
            public string ContractNumber { get; set; }
            public string InstitutionName { get; set; }
            public string ProjectNumber { get; set; }
        }
    }
}