namespace QQCPA.Helpers;

/// <summary>
/// Sys_Dictionary.Type 常量，对应数据库中的英文 Type 值。
/// 所有字典查询必须使用这些常量，避免硬编码中英文不匹配。
/// </summary>
public static class DictType
{
    // 客户管理
    public const string CustomerType = "CustomerType";             // 客户类型
    public const string CustomerCategory = "CustomerCategory";     // 客户类别
    public const string OrganizationalType = "OrganizationalType"; // 组织形式
    public const string Industry = "Industry";                     // 所属行业
    public const string CustomerSource = "CustomerSource";         // 客户来源
    public const string Credit = "Credit";                         // 信用

    // 通用
    public const string Status = "Status";                         // 状态
    public const string Category = "Category";                     // 角色/分类
    public const string Region = "Region";                         // 地域
    public const string Station = "Station";                       // 服务类型/岗位
    public const string Type = "Type";                             // 机构类型

    // 流程
    public const string CirculationMethod = "CirculationMethod";   // 流转方式
    public const string CirculationRule = "CirculationRule";       // 流转规则
    public const string Opinion = "Opinion";                       // 审批意见

    // 财务
    public const string InvoiceType = "InvoiceType";               // 发票类型
    public const string FinaInvoice = "Fina_Invoice";              // 发票状态
    public const string FinaPayable = "Fina_Payable";              // 应付状态
    public const string FinaReceiveable = "Fina_Receiveable";      // 应收状态
    public const string RealCollectionType = "RealCollectionType"; // 实收类型
    public const string HasPayableType = "HasPayableType";         // 应付类型
    public const string HasPayableTargetType = "HasPayableTargetType"; // 应付对象类型
    public const string PaymentType = "PaymentType";               // 付款类型
    public const string PaymentMode = "PaymentMode";               // 付款方式
    public const string PaymentObject = "PaymentObject";           // 付款对象

    // 人事
    public const string Education = "Education";                   // 学历
    public const string TopDegree = "TopDegree";                   // 最高学位
    public const string ProfessionalTitle = "ProfessionalTitle";   // 职称
    public const string Certification = "Certification";           // 执业资格
    public const string Level = "Level";                           // 级别

    // 项目
    public const string ProjectStatus = "ProjectStatus";           // 项目状态
}

/// <summary>
/// Sys_User.Status 字典值（Sys_Dictionary 中 TableName="Sys_User" + Type="Status"）。
/// 数据库实际值为字典自增 ID，并非 0/1。取业务人员/有效用户时应排除"终止"。
/// 历史遗留：部分代码误用 Status==1，库中无此值，会过滤出空集。
/// </summary>
public static class UserStatus
{
    public const short Potential = 27;  // 潜在
    public const short Normal = 28;     // 正常
    public const short Abort = 29;      // 终止
}
