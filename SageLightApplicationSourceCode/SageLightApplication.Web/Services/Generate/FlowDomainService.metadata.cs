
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


    // MetadataTypeAttribute 将 Flow_BaseInfoMetadata 标识为类
    //，以携带 Flow_BaseInfo 类的其他元数据。
    [MetadataTypeAttribute(typeof(Flow_BaseInfo.Flow_BaseInfoMetadata))]
    public partial class Flow_BaseInfo
    {

        // 通过此类可将自定义特性附加到
        //Flow_BaseInfo 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Flow_BaseInfoMetadata
        {

            // 元数据类不会实例化。
            private Flow_BaseInfoMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            public Nullable<bool> Flag { get; set; }

            public EntityCollection<Flow_DealTransation> Flow_DealTransation { get; set; }

            [Display(Name = "表单类型")]
            public Flow_FormType Flow_FormType { get; set; }

            public EntityCollection<Flow_Node> Flow_Node { get; set; }

            public int FlowID { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string FlowName { get; set; }

            [Display(Name = "表单")]
            public int FormTypeID { get; set; }

            [Display(Name = "版本", Description = "请输入整数")]
            public Nullable<short> Version { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Flow_DealTransationMetadata 标识为类
    //，以携带 Flow_DealTransation 类的其他元数据。
    [MetadataTypeAttribute(typeof(Flow_DealTransation.Flow_DealTransationMetadata))]
    public partial class Flow_DealTransation
    {

        // 通过此类可将自定义特性附加到
        //Flow_DealTransation 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Flow_DealTransationMetadata
        {

            // 元数据类不会实例化。
            private Flow_DealTransationMetadata()
            {
            }
            [Display(Name = "完成时间")]
            public DateTime CompleteTime { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            [Display(Name = "是否处理")]
            public short DealFlag { get; set; }

            [Display(Name = "处理人")]
            public string DealUser { get; set; }

            public Flow_BaseInfo Flow_BaseInfo { get; set; }

            public Flow_Node Flow_Node { get; set; }

            public EntityCollection<Flow_Opinion> Flow_Opinion { get; set; }

            [Display(Name = "表单")]
            public Nullable<int> FlowID { get; set; }

            public bool isCurrentDeal { get; set; }

            public int NodeID { get; set; }

            [Display(Name = "查看人")]
            public string Reader { get; set; }

            public string ToDoUser { get; set; }

            public string TransationGUID { get; set; }

            public int TransationID { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Flow_FormTypeMetadata 标识为类
    //，以携带 Flow_FormType 类的其他元数据。
    [MetadataTypeAttribute(typeof(Flow_FormType.Flow_FormTypeMetadata))]
    public partial class Flow_FormType
    {

        // 通过此类可将自定义特性附加到
        //Flow_FormType 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Flow_FormTypeMetadata
        {

            // 元数据类不会实例化。
            private Flow_FormTypeMetadata()
            {
            }
            [Display(Name = "说明")]
            public string Description { get; set; }

            public EntityCollection<Flow_BaseInfo> Flow_BaseInfo { get; set; }

            public int FormTypeID { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string FormTypeName { get; set; }

            [Display(Name = "模块")]
            public string ModuleID { get; set; }

            [Display(Name = "服务类型")]
            public int ServiceTypeID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Flow_NodeMetadata 标识为类
    //，以携带 Flow_Node 类的其他元数据。
    [MetadataTypeAttribute(typeof(Flow_Node.Flow_NodeMetadata))]
    public partial class Flow_Node
    {

        // 通过此类可将自定义特性附加到
        //Flow_Node 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Flow_NodeMetadata
        {

            // 元数据类不会实例化。
            private Flow_NodeMetadata()
            {
            }

            [Display(Name = "流转方式")]
            public Int16 CirculationMethod { get; set; }

            [Display(Name = "流转规则")]
            public Int16 CirculationRule { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            public Flow_BaseInfo Flow_BaseInfo { get; set; }

            public EntityCollection<Flow_DealTransation> Flow_DealTransation { get; set; }

            public int FlowID { get; set; }

            [Display(Name = "下一步")]
            public string NextNode { get; set; }

            public int NodeID { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string NodeName { get; set; }

            [Display(Name = "授权角色")]
            public string Roles { get; set; }

            [Display(Name = "排序")]
            public Nullable<int> Sort { get; set; }

            [Display(Name = "状态")]
            public Nullable<Int16> Status { get; set; }

            [Display(Name = "授权用户")]
            public string Users { get; set; }

            public bool isStartNode { get; set; }

            public bool isCreateNumber { get; set; }

            public bool SendEmail { get; set; }

            public bool SendSMS { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Flow_OpinionMetadata 标识为类
    //，以携带 Flow_Opinion 类的其他元数据。
    [MetadataTypeAttribute(typeof(Flow_Opinion.Flow_OpinionMetadata))]
    public partial class Flow_Opinion
    {

        // 通过此类可将自定义特性附加到
        //Flow_Opinion 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Flow_OpinionMetadata
        {

            // 元数据类不会实例化。
            private Flow_OpinionMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Flow_DealTransation Flow_DealTransation { get; set; }

            public string Opinion { get; set; }

            public int OpinionID { get; set; }

            public Nullable<int> TransationID { get; set; }

            public Nullable<int> UserID { get; set; }
        }
    }

    #region 提供给工作流控件的处理数据
    [MetadataTypeAttribute(typeof(spGetNodeInfoByTransationGUID_Result.spGetNodeInfoByTransationGUID_ResultMetadata))]
    public partial class spGetNodeInfoByTransationGUID_Result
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
        internal sealed class spGetNodeInfoByTransationGUID_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetNodeInfoByTransationGUID_ResultMetadata()
            {
            }
            [Key]
            public int TransationID { get; set; }

            public Nullable<int> NodeID { get; set; }
            
            public string NodeName { get; set; }

            public Nullable<DateTime> CompleteTime { get; set; }
            public string DealUser { get; set; }
            public bool isCurrentDeal { get; set; }
        }
    }
    #endregion

    #region 
    [MetadataTypeAttribute(typeof(spGetOpinionByTransationGUID_Result.spGetOpinionByTransationGUID_ResultMetadata))]
    public partial class spGetOpinionByTransationGUID_Result
    {

        internal sealed class spGetOpinionByTransationGUID_ResultMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private spGetOpinionByTransationGUID_ResultMetadata()
            {
            }
            [Key]
            public int TransationID { get; set; }

            public string NodeName { get; set; }

            public Nullable<DateTime> CompleteTime { get; set; }
            public string DealUser { get; set; }
            public string Opinion { get; set; }
            public string ToDoUser { get; set; }
            public bool isCurrentDeal { get; set; }
            public string FlowName { get; set; }
        }
    }
    #endregion
}
