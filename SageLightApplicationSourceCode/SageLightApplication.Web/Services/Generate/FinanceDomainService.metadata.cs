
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

    [MetadataTypeAttribute(typeof(GetSumData_Result.GetSumData_ResultMetadata))]
    public partial class GetSumData_Result
    {
        internal sealed class GetSumData_ResultMetadata
        {
            #region 基元属性
            public Nullable<decimal> AccountReceiveable { get; set; }
            public Nullable<decimal> HasAmount { get; set; }
            public Nullable<decimal> NotHasAmount { get; set; }
            public Nullable<decimal> RecivedBalanceAmount { get; set; }
            public Nullable<decimal> Payable { get; set; }
            public Nullable<decimal> HasPayable { get; set; }
            public Nullable<decimal> NotPayable { get; set; }
            public Nullable<decimal> PayableBalanceAmount { get; set; }
            public Nullable<decimal> InvoiceAmount { get; set; }
            public Nullable<decimal> Profit { get; set; }
            #endregion
        }
    }
    // MetadataTypeAttribute 将 Fina_HasPayableMetadata 标识为类
    //，以携带 Fina_HasPayable 类的其他元数据。
    [MetadataTypeAttribute(typeof(Fina_HasPayable.Fina_HasPayableMetadata))]
    public partial class Fina_HasPayable
    {

        // 通过此类可将自定义特性附加到
        //Fina_HasPayable 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Fina_HasPayableMetadata
        {

            // 元数据类不会实例化。
            private Fina_HasPayableMetadata()
            {
            }
            public int HasPayableID { get; set; }

            public Nullable<int> RealPayableID { get; set; }

            [Display(Name = "已付内容")]
            [Required(ErrorMessage = "不能为空")]
            public string Title { get; set; }
            [Display(Name = "合同")]
            [Required(ErrorMessage = "不能为空")]
            public int ContractID { get; set; }
            [Display(Name = "项目")]
            [Required(ErrorMessage = "不能为空")]
            public int ProjectID { get; set; }

            public short HasPayableType { get; set; }

            public int HasPayableTarget { get; set; }
            [Display(Name = "已付金额")]
            //[CustomValidation(typeof(DataValidator), "AmountValueValid", ErrorMessage = "请输入正整数")]
            public Nullable<decimal> Amount { get; set; }

            public Nullable<decimal> BalanceAmount { get; set; }

            public Nullable<DateTime> HasPayableDate { get; set; }

            public string Description { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public Nullable<short> HasPayableTargetType { get; set; }

            public string HasPayableTargetAnother { get; set; }

            public string ReaderID { get; set; }

            public string EditorID { get; set; }
          
        }
    }

    // MetadataTypeAttribute 将 Fina_HasReceivedMetadata 标识为类
    //，以携带 Fina_HasReceived 类的其他元数据。
    [MetadataTypeAttribute(typeof(Fina_HasReceived.Fina_HasReceivedMetadata))]
    public partial class Fina_HasReceived
    {

        // 通过此类可将自定义特性附加到
        //Fina_HasReceived 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Fina_HasReceivedMetadata
        {

            // 元数据类不会实例化。
            private Fina_HasReceivedMetadata()
            {
            }
            public int HasReceivedID { get; set; }

            public Nullable<int> RealCollectionID { get; set; }

            [Display(Name = "已收内容")]
            [Required(ErrorMessage = "不能为空")]
            public string Title { get; set; }
            [Display(Name = "合同")]
            [Required(ErrorMessage = "不能为空")]
            public Nullable<int> ContractID { get; set; }
            [Display(Name = "项目")]
            [Required(ErrorMessage = "不能为空")]
            public Nullable<int> ProjectID { get; set; }
            [Display(Name = "已收金额")]
            [Required(ErrorMessage = "不能为空")]
            //[CustomValidation(typeof(DataValidator), "AmountValueValid", ErrorMessage = "请输入大于0的正整数")]
            public Nullable<decimal> Amount { get; set; }
            public Nullable<DateTime> PaymentsReceivedDate { get; set; }
            public Nullable<decimal> BalanceAmount { get; set; }
            public string Description { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public int CreateUserID { get; set; }

            public string ReaderID { get; set; }

            public string EditorID { get; set; }
          
        }
    }

    // MetadataTypeAttribute 将 Fina_InvoiceMetadata 标识为类
    //，以携带 Fina_Invoice 类的其他元数据。
    [MetadataTypeAttribute(typeof(Fina_Invoice.Fina_InvoiceMetadata))]
    public partial class Fina_Invoice
    {

        // 通过此类可将自定义特性附加到
        //Fina_Invoice 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Fina_InvoiceMetadata
        {

            // 元数据类不会实例化。
            private Fina_InvoiceMetadata()
            {
            }
            public int InvoiceID { get; set; }

            [Display(Name = "项目", Description = "不能为空")]
            [Required(ErrorMessage = "项目不能为空")]
            public string Title { get; set; }

            [Display(Name = "金额", Description = "不能为空")]
            [Required(ErrorMessage = "金额不能为空")]
            public Nullable<decimal> Amount { get; set; }

            [Display(Name = "付款单位", Description = "不能为空")]
            [Required(ErrorMessage = "付款单位不能为空")]
            public int CustomerID { get; set; }

            [Display(Name = "收款机构", Description = "不能为空")]
            [Required(ErrorMessage = "收款机构不能为空")]
            public Nullable<byte> InstitutionID { get; set; }

            [Display(Name = "发票类型", Description = "不能为空")]
            [Required(ErrorMessage = "请选择发票类型")]
            public Nullable<short> Type { get; set; }
            public string InvoiceCode { get; set; }
            public Nullable<DateTime> InvoiceDate { get; set; }
            public string InvoiceNumber { get; set; }

            public Nullable<int> InvoicingUser { get; set; }

            [Display(Name = "合同", Description = "不能为空")]
            [Required(ErrorMessage = "合同不能为空")]
            public Nullable<int> ContractID { get; set; }

            public Nullable<short> Status { get; set; }

            public string Description { get; set; }

            public string TransationGUID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public string ReaderID { get; set; }

            public string EditorID { get; set; }

            public string CompanyName { get; set; }
            public string PayTaxesNumber { get; set; }
            public string Address { get; set; }
            public string PhoneNumber { get; set; }
            public string BankNumber { get; set; }
            public string AccountNumber { get; set; }
            public string OpenBank { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Fina_InvoiceDetailMetadata 标识为类
    //，以携带 Fina_InvoiceDetail 类的其他元数据。
    [MetadataTypeAttribute(typeof(Fina_InvoiceDetail.Fina_InvoiceDetailMetadata))]
    public partial class Fina_InvoiceDetail
    {

        // 通过此类可将自定义特性附加到
        //Fina_InvoiceDetail 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Fina_InvoiceDetailMetadata
        {

            // 元数据类不会实例化。
            private Fina_InvoiceDetailMetadata()
            {
            }

            public Nullable<decimal> Amount { get; set; }

            public Nullable<int> ContractID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public Fina_Invoice Fina_Invoice { get; set; }

            public int InvoiceDetailID { get; set; }

            public Nullable<int> InvoiceID { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Fina_RealCollectionMetadata 标识为类
    //，以携带 Fina_RealCollection 类的其他元数据。
    [MetadataTypeAttribute(typeof(Fina_RealCollection.Fina_RealCollectionMetadata))]
    public partial class Fina_RealCollection
    {

        // 通过此类可将自定义特性附加到
        //Fina_RealCollection 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Fina_RealCollectionMetadata
        {

            // 元数据类不会实例化。
            private Fina_RealCollectionMetadata()
            {
            }

            public int RealCollectionID { get; set; }
            [Display(Name = "实收内容", Description = "不能为空")]
            [Required(ErrorMessage = "实收内容不能为空")]
            public string Title { get; set; }
            [Display(Name = "金额", Description = "不能为空")]
            [CustomValidation(typeof(DataValidator), "AmountValueValid", ErrorMessage = "请输入正整数")]
            [Required(ErrorMessage = "金额不能为空")]
            public Nullable<decimal> Amount { get; set; }
            [Display(Name = "收款日期", Description = "不能为空")]
            [Required(ErrorMessage = "收款日期不能为空")]
            public Nullable<DateTime> RealCollectionTime { get; set; }
            [Display(Name = "收款机构", Description = "请选择机构")]
            [Required(ErrorMessage = "请选择机构")]
            public Nullable<short> InstitutionID { get; set; }
            [Display(Name = "收款账户", Description = "请选择机构账户")]
            [Required(ErrorMessage = "请选择机构账户")]
            public Nullable<int> AccountID { get; set; }
            //[Display(Name = "流水号", Description = "不可为空")]
            //[CustomValidation(typeof(DataValidator),"LetterAndNumberValid",ErrorMessage="请输入26个英文字母或者数字")]
            //[Required(ErrorMessage = "流水号不能为空")]
            public string SerialNumber { get; set; }
            public string Description { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }  
        }
    }

    // MetadataTypeAttribute 将 Fina_RealPayableMetadata 标识为类
    //，以携带 Fina_RealPayable 类的其他元数据。
    [MetadataTypeAttribute(typeof(Fina_RealPayable.Fina_RealPayableMetadata))]
    public partial class Fina_RealPayable
    {

        // 通过此类可将自定义特性附加到
        //Fina_RealPayable 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Fina_RealPayableMetadata
        {

            // 元数据类不会实例化。
            private Fina_RealPayableMetadata()
            {
            }

            public int RealPayableID { get; set; }
            [Display(Name = "实付内容", Description = "不能为空")]
            [Required(ErrorMessage = "实付内容不能为空")]
            public string Title { get; set; }
            [Display(Name = "金额", Description = "不能为空")]
            [Required(ErrorMessage = "金额不能为空")]
            [CustomValidation(typeof(DataValidator), "AmountValueValid", ErrorMessage = "请输入正整数")]
            public Nullable<decimal> Amount { get; set; }
            public short RealPayableWay { get; set; }
            public string PayableTarget { get; set; }
            [Display(Name = "收款机构", Description = "请选择机构")]
            [Required(ErrorMessage = "请选择机构")]
            public Nullable<byte> InstitutionID { get; set; }
            [Display(Name = "收款账户", Description = "请选择机构账户")]
            [Required(ErrorMessage = "请选择机构账户")]
            public Nullable<int> AccountID { get; set; }
            [Display(Name = "流水号", Description = "不可为空")]
            [CustomValidation(typeof(DataValidator), "LetterAndNumberValid", ErrorMessage = "请输入26个英文字母或者数字")]
            [Required(ErrorMessage = "流水号不能为空")]
            public string SerialNumber { get; set; }
            [Display(Name = "付款日期", Description = "不能为空")]
            [Required(ErrorMessage = "付款日期不能为空")]
            public Nullable<DateTime> PayableTime { get; set; }

            public string Description { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public string ReaderID { get; set; }

            public string EditorID { get; set; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetFina_RealCollection_Result.spGetFina_RealCollectionBaseInfo_ResultMetadata))]
    public partial class spGetFina_RealCollection_Result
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
        internal sealed class spGetFina_RealCollectionBaseInfo_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetFina_RealCollectionBaseInfo_ResultMetadata()
            {
            }
            [Key]
            public string ReceivedContractKey { get; set; }
            public int ContractID { set; get; }
            public string Name { set; get; }
            public decimal ReceivedAmount { set; get; }
            public decimal HasReceivedAmount { set; get; }
            public decimal ReceivedBalanceAmount { set; get; }
            public decimal NotPaying { set; get; }
            public int isHasReceived { set; get; }
            public decimal isReceivedBalance { set; get; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetContractRevicedByCondition_Result.spGetContractRevicedByCondition_ResultMetadata))]
    public partial class spGetContractRevicedByCondition_Result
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
        internal sealed class spGetContractRevicedByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetContractRevicedByCondition_ResultMetadata()
            {
            }
            public int ContractID { set; get; }
            [Key]
            public decimal ReceiveableAmount { set; get; }
            
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetAllReceiveableAmount_Result.spGetAllReceiveableAmount_ResultMetadata))]
    public partial class spGetAllReceiveableAmount_Result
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
        internal sealed class spGetAllReceiveableAmount_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetAllReceiveableAmount_ResultMetadata()
            {
            }
            public int ContractID { set; get; }
            [Key]
            public decimal AllReceiveableAmount { set; get; }

        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetHasRevicedByCondition_Result.spGetHasRevicedByCondition_ResultMetadata))]
    public partial class spGetHasRevicedByCondition_Result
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
        internal sealed class spGetHasRevicedByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetHasRevicedByCondition_ResultMetadata()
            {
            }
            [Key]
            public string AmountKey { get; set; }
            public Nullable<int> ContractID { set; get; }
            public Nullable<int> ProjectID { set; get; }
            public string ProjectNumber { set; get; }
            public Nullable<decimal> Amount { set; get; }
            public string Title { set; get; }
            public Nullable<int> RealCollectionID { set; get; }
            public Nullable<DateTime> PaymentsReceivedDate { set; get; }
            public Nullable<decimal> BalanceAmount { set; get; }
        }
    }
    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetHasRevicedListByCondition_Result.spGetHasRevicedListByCondition_ResultMetadata))]
    public partial class spGetHasRevicedListByCondition_Result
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
        internal sealed class spGetHasRevicedListByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetHasRevicedListByCondition_ResultMetadata()
            {
            }
            [Key]
            public Nullable<Guid> ReceivedAmountKey { get; set; }
            public Nullable<int> ContractID{get;set;}
            public Nullable<int> RealCollectionID{get;set;}
            public Nullable<int> ProjectID{get;set;}
            public string ProjectNumber{get;set;}
            public Nullable<decimal> HasRecevied{get;set;}
            public Nullable<decimal> BalanceAmount{get;set;}
            public Nullable<decimal> ReceivedAmount{get;set;}
            public Nullable<decimal> NoPaying{get;set;}
            public Nullable<int> IsBalance{get;set;}
        }
    }
    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetHasRevicedByProjectID_Result.spGetHasRevicedByProjectID_ResultMetadata))]
    public partial class spGetHasRevicedByProjectID_Result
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
        internal sealed class spGetHasRevicedByProjectID_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetHasRevicedByProjectID_ResultMetadata()
            {
            }
            [Key]
            public Nullable<Guid> AmountKey { get; set; }
            public int ContractID { set; get; }
            public int ProjectID { set; get; }
            public string ContractNumber { set; get; }
            public Nullable<decimal> BalanceAmount { set; get; }
            public Nullable<int> RealCollectionID { set; get; }
            public string Title { get; set; }
            public Nullable<decimal> Amount { get; set; }
            public Nullable<DateTime> PaymentsReceivedDate { get; set; }
        }
    }
    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetHasPayableByCondition_Result.spGetPayableByCondition_ResultMetadata))]
    public partial class spGetHasPayableByCondition_Result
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
        internal sealed class spGetPayableByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetPayableByCondition_ResultMetadata()
            {
            }
            [Key]
            public string AmountKey { get; set; }
            public Nullable<int> ContractID { set; get; }
            public Nullable<int> ProjectID { set; get; }
            public string ProjectNumber { set; get; }
            public Nullable<decimal> Amount { set; get; }
            public string Title { set; get; }
            public Nullable<int> RealPayableID { set; get; }
            public Nullable<decimal> BalanceAmount { set; get; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetFlowBaseInfo_Result.spGetFlowBaseInfo_ResultMetadata))]
    public partial class spGetFlowBaseInfo_Result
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
        internal sealed class spGetFlowBaseInfo_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetFlowBaseInfo_ResultMetadata()
            {
            }
            [Key]
            public int InvoiceID { set; get; }
            public string Title { set; get; }
            public int Status { set; get; }
            public DateTime CreateTime { set; get; }
            public decimal Amount { set; get; }
        }
    }

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetCollectionInfoByContractID_Result.spGetCollectionInfoByContractID_ResultMetadata))]
    public partial class spGetCollectionInfoByContractID_Result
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
        internal sealed class spGetCollectionInfoByContractID_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetCollectionInfoByContractID_ResultMetadata()
            {
            }
            [Key]
            public string Title { set; get; }
            public int ContractID { set; get; }
            public decimal Amount { set; get; }
            public int Description { set; get; }
            public string ProjectNumber { set; get; } 
        }
    }
    [MetadataTypeAttribute(typeof(spGetFina_InvoiceListByCondition_Result.spGetFina_InvoiceListByCondition_ResultMetadate))]
    public partial class spGetFina_InvoiceListByCondition_Result
    {
        internal sealed class spGetFina_InvoiceListByCondition_ResultMetadate
        {
            private spGetFina_InvoiceListByCondition_ResultMetadate()
            { }
            public int InvoiceID { get; set; }
            public string Title { get; set; }
            public Nullable<decimal> Amount { get; set; }
            public Nullable<short> Type { get; set; }
            public int CustomerID { get; set; }
            public Nullable<byte> InstitutionID { get; set; }
            public string InvoiceCode { get; set; }
            public Nullable<DateTime> InvoiceDate { get; set; }
            public string InvoiceNumber { get; set; }
            public Nullable<int> InvoicingUser { get; set; }
            public Nullable<int> ContractID { get; set; }
            public Nullable<short> Status { get; set; }
            public string Description { get; set; }
            public string TransationGUID { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }
            public string ContractName { get; set; }
            public string CustName { get; set; }
            public string StatusName { get; set; }
            public string InstitutionName { get; set; }
            public string InvoicingUserName { get; set; }
        }
    }
    #region 财务数据总表数据集

    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetFinanceListByCondition_Result.spGetFinanceListByCondition_ResultMetadata))]
    public partial class spGetFinanceListByCondition_Result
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
        internal sealed class spGetFinanceListByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetFinanceListByCondition_ResultMetadata()
            {
            }

            [Key]
            public string ContractSettleID { get; set; }
            public string Name { get; set; }
            public int ContractID { get; set; }
            public Nullable<bool> IsSettlement { get; set; }
            public Nullable<decimal> AccountReceiveable { get; set; }
            public Nullable<decimal> HasAmount { get; set; }
            public Nullable<decimal> NotHasAmount { get; set; }
            public Nullable<decimal> RecivedBalanceAmount { get; set; }
            public Nullable<decimal> Payable { get; set; }
            public Nullable<decimal> HasPayable { get; set; }
            public Nullable<decimal> NotPayable { get; set; }
            public Nullable<decimal> PayableBalanceAmount { get; set; }
            public Nullable<decimal> InvoiceAmount { get; set; }
            public Nullable<decimal> Profit { get; set; }
            public Nullable<int> isRecieceBalance { get; set; }
            public Nullable<int> isHasReciece { get; set; }
            public Nullable<int> isPayBalance { get; set; }
            public Nullable<int> isHasPay { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetProFinanceListByCondition_Result.spGetProFinanceListByCondition_ResultMetadata))]
    public partial class spGetProFinanceListByCondition_Result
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
        internal sealed class spGetProFinanceListByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetProFinanceListByCondition_ResultMetadata()
            {
            }

            [Key]
            public string ProjectSettleID { get; set; }
            public string Name { get; set; }
            public int ProjectID { get; set; }
            public Nullable<bool> IsPerformance { get; set; }
            public Nullable<decimal> AccountReceiveable { get; set; }
            public Nullable<decimal> HasAmount { get; set; }
            public Nullable<decimal> NotHasAmount { get; set; }
            public Nullable<decimal> RecivedBalanceAmount { get; set; }
            public Nullable<decimal> Payable { get; set; }
            public Nullable<decimal> HasPayable { get; set; }
            public Nullable<decimal> NotPayable { get; set; }
            public Nullable<decimal> PayableBalanceAmount { get; set; }
            public Nullable<decimal> Profit { get; set; }
            public Nullable<int> isRecieceBalance { get; set; }
            public Nullable<int> isHasReciece { get; set; }
            public Nullable<int> isPayBalance { get; set; }
            public Nullable<int> isHasPay { get; set; }
        }
    }
    #endregion 

    #region 合同付款信息
    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetFinancePayableByCondition_Result.spGetFinancePayableByCondition_ResultMetadata))]
    public partial class spGetFinancePayableByCondition_Result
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
        internal sealed class spGetFinancePayableByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetFinancePayableByCondition_ResultMetadata()
            {
            }

            [Key]
            public string ContractSettleID { get;set;}
            public int ContractID { get; set; }
            public Nullable<decimal> PayableAmount { get; set; }

            public Nullable<decimal> HasPayableAmount { get; set; }

            public Nullable<decimal> PayableBalanceAmount { get; set; }

            public Nullable<decimal> NotPaying { get; set; }
            public string Name { get; set; }
            public Nullable<int> isHasPay { get; set; }
            public int isPayBalance { get; set; }
          
        }
    }
    #endregion


    #region 项目付款信息
    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetContactPayableInfoByCondition_Result.spGetContactPayableInfoByCondition_ResultMetadata))]
    public partial class spGetContactPayableInfoByCondition_Result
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
        internal sealed class spGetContactPayableInfoByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetContactPayableInfoByCondition_ResultMetadata()
            {
            }
            [Key]
            public string AmountKey { get; set; }
            public int ContractID { get; set; }
            public int ProjectID { get; set; }
            [Display(Name = "项目已付")]
            public Nullable<decimal> HasPaying { get; set; }
            [Display(Name = "项目应付")]
            public Nullable<decimal> Paying { get; set; }

            public string ProjectNumber { get; set; }

            public Nullable<decimal> BalanceAccount { get; set; }

            public Nullable<decimal> NoPaying { get; set; } 
            
            public Nullable<decimal> RealPayableID { get; set; }

            public Nullable<int> IsBalance { get; set; }
        }
    }
    #endregion
    #region 合同付款信息
    // The MetadataTypeAttribute identifies Proj_WorkPlanMetadata as the class
    // that carries additional metadata for the Proj_WorkPlan class.
    [MetadataTypeAttribute(typeof(spGetProject_PayableInfoByCondition_Result.spGetProject_PayableInfoByCondition_ResultMetadata))]
    public partial class spGetProject_PayableInfoByCondition_Result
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
        internal sealed class spGetProject_PayableInfoByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetProject_PayableInfoByCondition_ResultMetadata()
            {
            }
            [Key]
            public string AmountKey { get; set; }
            public int ContractID { get; set; }
            public int ProjectID { get; set; }
            public Nullable<decimal> HasPaying { get; set; }

            public Nullable<decimal> Paying { get; set; }

            public string ContractNumber { get; set; }

            public Nullable<decimal> BalanceAccount { get; set; }

            public Nullable<decimal> NoPaying { get; set; }

            public Nullable<decimal> RealPayableID { get; set; }

            public Nullable<int> IsBalance { get; set; }
        }
    }
    #endregion

    #region 实付信息
    [MetadataTypeAttribute(typeof(spGetFina_RealPayableByCondition_Result.spGetFina_RealPayableByCondition_ResultMetadata))]
    public partial class spGetFina_RealPayableByCondition_Result
    {
        internal sealed class spGetFina_RealPayableByCondition_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetFina_RealPayableByCondition_ResultMetadata()
            {
            }
            public int RealPayableID { get; set; }
            public string Title { get; set; }
            public Nullable<decimal> Amount { get; set; }
            public short RealPayableWay { get; set; }
            public string PayableTarget { get; set; }
            public Nullable<byte> InstitutionID { get; set; }
            public Nullable<DateTime> PayableTime { get; set; }
            public string Description { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }
            public string InstitutionName { get; set; }
            public string AccountInfo { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetFina_HasPayableByRealID_Result.spGetFina_HasPayableByRealID_ResultMetadata))]
    public partial class spGetFina_HasPayableByRealID_Result
    {
        internal sealed class spGetFina_HasPayableByRealID_ResultMetadata
        {
            private spGetFina_HasPayableByRealID_ResultMetadata()
            { }
            public int HasPayableID { get; set; }
            public Nullable<int> RealPayableID { get; set; }
            public string Title { get; set; }
            public int ContractID { get; set; }
            public int ProjectID { get; set; }
            public short HasPayableType { get; set; }
            public int HasPayableTarget { get; set; }
            public Nullable<decimal> Amount { get; set; }
            public Nullable<decimal> BalanceAmount { get; set; }
            public Nullable<DateTime> HasPayableDate { get; set; }
            public string Description { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public Nullable<short> HasPayableTargetType { get; set; }
            public string HasPayableTargetAnother { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }
            public string ContractNumber{ get; set; }
            public string ProjectNumber { get; set; }
        }
    }
    #endregion
    #region 实收信息
    [MetadataTypeAttribute(typeof(spGetFina_RealCollectionByCondition_Result.spGetFina_RealCollectionByCondition_ResultMetadate))]
    public partial class spGetFina_RealCollectionByCondition_Result
    {
        internal sealed class spGetFina_RealCollectionByCondition_ResultMetadate
        {
            private spGetFina_RealCollectionByCondition_ResultMetadate()
            { }

            public int RealCollectionID { get; set; }            
            public string Title{get;set;}            
            public Nullable<decimal> Amount{get;set;}            
            public Nullable<DateTime> RealCollectionTime{get;set;}
            public Nullable<short> InstitutionID { get; set; }            
            public Nullable<int> AccountID{get;set;}            
            public string SerialNumber{get;set;}            
            public string Description{get;set;}            
            public Nullable<DateTime> CreateTime{get;set;}            
            public Nullable<int> CreateUserID{get;set;}            
            public string ReaderID{get;set;}            
            public string EditorID{get;set;}            
            public string InstitutionName{get;set;}            
            public string AccountInfo{get;set;}
        }
    }
    [MetadataTypeAttribute(typeof(spGetFina_HasReceivedByRealID_Result.spGetFina_HasReceivedByRealID_ResultMetadata))]
    public partial class spGetFina_HasReceivedByRealID_Result
    {
        internal sealed class spGetFina_HasReceivedByRealID_ResultMetadata
        {
            private spGetFina_HasReceivedByRealID_ResultMetadata()
            { }
            public int HasReceivedID { get; set; }
            public Nullable<int> RealCollectionID { get; set; }
            public string Title { get; set; }
            public Nullable<int> ContractID { get; set; }
            public Nullable<int> ProjectID { get; set; }
            public Nullable<decimal> Amount { get; set; }
            public Nullable<decimal> BalanceAmount { get; set; }
            public Nullable<DateTime> PaymentsReceivedDate { get; set; }
            public string Description { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public string ReaderID { get; set; }
            public string EditorID { get; set; }
            public string ContractNumber { get; set; }
            public string ProjectNumber { get; set; }
        }
    }
    #endregion
}
