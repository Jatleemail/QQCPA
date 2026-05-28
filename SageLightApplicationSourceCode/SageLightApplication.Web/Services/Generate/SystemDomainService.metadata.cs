
namespace SageLightApplication.Web.Models
{
    using System;
    using System.ComponentModel.DataAnnotations;
    using System.Data.Objects.DataClasses;
    using SageLightApplication.Lib.Helper;
    using System.ServiceModel.DomainServices.Hosting;


    // MetadataTypeAttribute 将 Sys_USBTokenMetadata 标识为类
    //，以携带 Sys_USBToken 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_USBToken.Sys_USBTokenMetadata))]
    public partial class Sys_USBToken
    {

        // 通过此类可将自定义特性附加到
        //Sys_USBToken 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_USBTokenMetadata
        {

            // 元数据类不会实例化。
            private Sys_USBTokenMetadata()
            {
            }

            public int TokenID { get; set; }

            public string USBToken { get; set; }

            public int UserID { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_DictionaryMetadata 标识为类
    //，以携带 Sys_Dictionary 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_Dictionary.Sys_DictionaryMetadata))]
    public partial class Sys_Dictionary
    {

        // 通过此类可将自定义特性附加到
        //Sys_Dictionary 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_DictionaryMetadata
        {

            // 元数据类不会实例化。
            private Sys_DictionaryMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public short DictionaryID { get; set; }
       
            public string Name { get; set; }

            public Nullable<short> Sort { get; set; }
     
            public string TableName { get; set; }

            public string Type { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_InstitutionMetadata 标识为类
    //，以携带 Sys_Institution 类的其他元数据。

    [MetadataTypeAttribute(typeof(spGetSys_InstitutionByCondition_Result.spGetSys_InstitutionByCondition_ResultMetadata))]
    public partial class spGetSys_InstitutionByCondition_Result
    {
        // 通过此类可将自定义特性附加到
        //Sys_Institution 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class spGetSys_InstitutionByCondition_ResultMetadata
        {

            // 元数据类不会实例化。
            private spGetSys_InstitutionByCondition_ResultMetadata()
            {
            }
            public string Address { get; set; }
            public string ConnetPerson { get; set; }
            public Nullable<DateTime> CreateInstitutionTime { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public string Fax { get; set; }
            public string Info { get; set; }
            public byte InstitutionID { get; set; }
            public string LegalPerson { get; set; }
            public string Name { get; set; }
            public string Phone { get; set; }
            public string ShortName { get; set; }
            public Nullable<byte> Sort { get; set; }
            public string ZipCode { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(Sys_Institution.Sys_InstitutionMetadata))]
    public partial class Sys_Institution
    {

        // 通过此类可将自定义特性附加到
        //Sys_Institution 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_InstitutionMetadata
        {

            // 元数据类不会实例化。
            private Sys_InstitutionMetadata()
            {
            }

            [Display(Name = "地址")]
            public string Address { get; set; }

            [Display(Name = "联系人")]
            public string ConnetPerson { get; set; }
                        
            [Display(Name = "成立日期")]
            [DataType(DataType.Date,ErrorMessage="请输入正确的日期")]
            public Nullable<DateTime> CreateInstitutionTime { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "传真", Description = "请填入传真号码")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的传真号码")]
            public string Fax { get; set; }

            [Display(Name = "说明")]
            public string Info { get; set; }

            public byte InstitutionID { get; set; }

            [Display(Name = "法人代表")]
            public string LegalPerson { get; set; }
                        
            [Display(Name = "名称",Description="不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }

            [Display(Name="家庭电话",Description="输入整数值")]
            [Required(ErrorMessage="不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的电话")]
            public string Phone { get; set; }

            [Display(Name = "简称")]
            public string ShortName { get; set; }
            
            [Display(Name="排序号",Description="输入整数值")]
            public Nullable<byte> Sort { get; set; }

            [Display(Name = "邮编",Description="输入整数值")]
            [CustomValidation(typeof(DataValidator), "IsZipCodeValid", ErrorMessage = "请输入正确的邮编")]
            public string ZipCode { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_ModuleMetadata 标识为类
    //，以携带 Sys_Module 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_Module.Sys_ModuleMetadata))]
    public partial class Sys_Module
    {

        // 通过此类可将自定义特性附加到
        //Sys_Module 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_ModuleMetadata
        {

            // 元数据类不会实例化。
            private Sys_ModuleMetadata()
            {
            }

            public Nullable<int> CreateUserID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public string FilePath { get; set; }

            public string IconUri { get; set; }

            public Nullable<bool> isListMenu { get; set; }

            public Nullable<bool> isPublic { get; set; }

            public Nullable<bool> isRemoteOpen { get; set; }

            public string ModuleID { get; set; }

            public string ModuleName { get; set; }

            public string NavigateUri { get; set; }

            public string ParentModuleID { get; set; }

            public Nullable<short> Sort { get; set; }

            public EntityCollection<Sys_RoleModule> Sys_RoleModule { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_OrganizationMetadata 标识为类
    //，以携带 Sys_Organization 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_Organization.Sys_OrganizationMetadata))]
    public partial class Sys_Organization
    {

        // 通过此类可将自定义特性附加到
        //Sys_Organization 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_OrganizationMetadata
        {

            // 元数据类不会实例化。
            private Sys_OrganizationMetadata()
            {
            }
            [Display(Name = "地址")]
            public string Address { get; set; }

            [Display(Name = "联系人")]
            public string ConnetPerson { get; set; }

            [Display(Name = "创建时间")]
            public Nullable<DateTime> CreateOrganizationTime { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            [Display(Name = "传真", Description = "请填入传真号码")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的传真号码")]
            public string Fax { get; set; }

            [Display(Name = "关联机构")]
            public Nullable<byte> InstitutionID { get; set; }

            [Display(Name = "负责人")]
            public string Leader { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }

            public string OrganizationID { get; set; }

            public string ParentOrganizationID { get; set; }

            [Display(Name = "联系电话", Description = "输入整数值")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的电话")]
            public string Phone { get; set; }

            [Display(Name = "简称")]
            public string ShortName { get; set; }

            [Display(Name = "排序")]
            public Nullable<short> Sort { get; set; }

            [Display(Name = "类型")]
            public string Type { get; set; }

            [Display(Name = "邮编", Description = "输入整数值,不超过6位")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的邮编")]
            public string ZipCode { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_RoleMetadata 标识为类
    //，以携带 Sys_Role 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_Role.Sys_RoleMetadata))]
    public partial class Sys_Role
    {

        // 通过此类可将自定义特性附加到
        //Sys_Role 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_RoleMetadata
        {

            // 元数据类不会实例化。
            private Sys_RoleMetadata()
            {
            }
            [Display(Name = "类型")]
            public string Category { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            [Display(Name = "名称")]
            [Required(ErrorMessage = "不能为空")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            public string Name { get; set; }
            
            public short RoleID { get; set; }

            public EntityCollection<Sys_RoleModule> Sys_RoleModule { get; set; }

            public EntityCollection<Sys_UserRole> Sys_UserRole { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_RoleModuleMetadata 标识为类
    //，以携带 Sys_RoleModule 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_RoleModule.Sys_RoleModuleMetadata))]
    public partial class Sys_RoleModule
    {

        // 通过此类可将自定义特性附加到
        //Sys_RoleModule 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_RoleModuleMetadata
        {

            // 元数据类不会实例化。
            private Sys_RoleModuleMetadata()
            {
            }
            [Display(Name = "允许创建")]
            public Nullable<bool> CanCreate { get; set; }

            [Display(Name = "允许删除")]
            public Nullable<bool> CanDelete { get; set; }

            [Display(Name = "允许浏览")]
            public Nullable<bool> CanLook { get; set; }

            [Display(Name = "允许管理")]
            public Nullable<bool> CanManage { get; set; }

            [Display(Name = "允许编辑")]
            public Nullable<bool> CanModify { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "模块ID")]
            public string ModuleID { get; set; }

            [Display(Name = "角色")]
            public short RoleID { get; set; }

            public Sys_Module Sys_Module { get; set; }

            public Sys_Role Sys_Role { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_FileDictionaryMetadata 标识为类
    //，以携带 Sys_FileDictionary 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_FileDictionary.Sys_FileDictionaryMetadata))]
    public partial class Sys_FileDictionary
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
        internal sealed class Sys_FileDictionaryMetadata
        {

            // 元数据类不会实例化。
            private Sys_FileDictionaryMetadata()
            {
            }
            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public int FileDictionaryID { get; set; }

            public string FileType { get; set; }

            public Nullable<bool> isHaveSun { get; set; }

            public Nullable<byte> Level { get; set; }

            public string Name { get; set; }

            public Nullable<int> ParentID { get; set; }

            public string Path { get; set; }

            public Nullable<short> Sort { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_UserMetadata 标识为类
    //，以携带 Sys_User 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_User.Sys_UserMetadata))]
    public partial class Sys_User
    {

        // 通过此类可将自定义特性附加到
        //Sys_User 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_UserMetadata
        {

            // 元数据类不会实例化。
            private Sys_UserMetadata()
            {
            }
            [Display(Name = "家庭地址", Description = "输入整数值")]
            [Required(ErrorMessage = "家庭地址不能为空值")]
            public string Address { get; set; }

            [Display(Name = "出生年月")]
            [DataType(DataType.Date, ErrorMessage = "请输入正确的日期")]
            public Nullable<DateTime> Birthday { get; set; }

            [Display(Name = "手机号码", Description = "输入整数值")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的电话")]
            public string CellPhone { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            [Display(Name = "毕业院校")]
            [Required(ErrorMessage = "不能为空值")]
            public string GraduateSchool { get; set; }

            [Display(Name = "专业")]
            [Required(ErrorMessage = "不能为空值")]
            public string Professional { get; set; }

            [Display(Name = "紧急联系人")]
            [Required(ErrorMessage = "不能为空值")]
            public string EmergencyPerson { get; set; }

            [Display(Name = "联系人电话", Description = "输入整数值")]
            [Required(ErrorMessage = "联系人不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的电话")]
            public string EmergencyPhone { get; set; }

            [Display(Name = "文化程度",Description="不能为空值")]
            [Required(ErrorMessage = "文化程度不能为空值")]
            public string Education { get; set; }

            [Display(Name = "电子邮箱", Description = "输入*@*.*格式的邮箱地址")]
            [CustomValidation(typeof(DataValidator), "IsEmailValid", ErrorMessage = "请输入正确的电子邮箱地址")]
            public string Email { get; set; }

            [Display(Name = "密码")]
            [Required(ErrorMessage = "不能为空值")]
            public string EncryptPassword { get; set; }

            [Display(Name = "户籍")]
            [Required(ErrorMessage = "不能为空值")]
            public string FamilyRegister { get; set; }

            [Display(Name = "级别", Description = "不能为空值")]
            [Required(ErrorMessage = "级别不能为空值")]
            public string Level { get; set; }

            [Display(Name = "用户名")]
            [Required(ErrorMessage = "不能为空值")]
            public string LoginName { get; set; }

            public Nullable<DateTime> ModifyTime { get; set; }

            public string MSN { get; set; }

            [Display(Name = "姓名")]
            [Required(ErrorMessage = "不能为空")]
            public string Name { get; set; }

            [Display(Name = "所属部门",Description="不能为空值")]
            [Required(ErrorMessage = "所属部门不能为空值")]
            public string OrganizationID { get; set; }

            [Display(Name = "家庭电话", Description = "输入整数值")]
            [Required(ErrorMessage="家庭电话不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsPhoneNumberValid", ErrorMessage = "请输入正确的电话")]
            public string Phone { get; set; }

            [Display(Name = "职位")]
            [Required(ErrorMessage = "职位不能为空值")]
            public string Position { get; set; }

            [Display(Name = "职称")]
            public string Profession { get; set; }

            [Display(Name = "QQ")]
            [Required(ErrorMessage = "不能为空")]
            public string QQ { get; set; }

            [Display(Name = "资质", Description = "不能为空值")]
            [Required(ErrorMessage = "资质不能为空值")]
            public string Qualification { get; set; }

            [Display(Name = "性别")]
            [CustomValidation(typeof(DataValidator),"IsGenderValid",ErrorMessage="性别输入错误")]
            public string Sex { get; set; }

            [Display(Name = "状态")]
            public Int16 Status { get; set; }

            public EntityCollection<Sys_UserRole> Sys_UserRole { get; set; }

            [Display(Name = "学历",Description="不能为空值")]
            [Required(ErrorMessage = "学历不能为空值")]
            public string TopDegree { get; set; }

            public string UserGUID { get; set; }

            public int UserID { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_UserLogMetadata 标识为类
    //，以携带 Sys_UserLog 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_UserLog.Sys_UserLogMetadata))]
    public partial class Sys_UserLog
    {

        // 通过此类可将自定义特性附加到
        //Sys_UserLog 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_UserLogMetadata
        {

            // 元数据类不会实例化。
            private Sys_UserLogMetadata()
            {
            }

            public Nullable<DateTime> BeginTime { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            public Nullable<DateTime> EndTime { get; set; }

            public Nullable<int> OrganizationID { get; set; }

            public int UserID { get; set; }

            public int UserLogID { get; set; }

            public string WorkContent { get; set; }

            public string WorkType { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_UserRoleMetadata 标识为类
    //，以携带 Sys_UserRole 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_UserRole.Sys_UserRoleMetadata))]
    public partial class Sys_UserRole
    {

        // 通过此类可将自定义特性附加到
        //Sys_UserRole 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_UserRoleMetadata
        {

            // 元数据类不会实例化。
            private Sys_UserRoleMetadata()
            {
            }

            public DateTime CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "角色")]
            public short RoleID { get; set; }

            public Sys_Role Sys_Role { get; set; }

            public Sys_User Sys_User { get; set; }

            [Display(Name = "用户")]
            public int UserID { get; set; }
        }
    }

    [MetadataTypeAttribute(typeof(spGetModuleByRoleID_Result.spGetModuleByRoleID_ResultMetadata))]
    public partial class spGetModuleByRoleID_Result
    {

        // 通过此类可将自定义特性附加到
        //spGetModuleByRoleID_Result 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class spGetModuleByRoleID_ResultMetadata
        {

            // 元数据类不会实例化。
            private spGetModuleByRoleID_ResultMetadata()
            {
            }

            public Nullable<bool> CanCreate { get; set; }
            public Nullable<bool> CanDelete { get; set; }
            public Nullable<bool> CanLook { get; set; }
            public Nullable<bool> CanManage { get; set; }
            public Nullable<bool> CanModify { get; set; }
            public string CategoryName { get; set; }
            public string ParentName { get; set; }
            [Key]
            public string ModuleID { get; set; }
            public string ModuleName { get; set; }
            [Key]
            public Int16 RoleID { get; set; }
        }
    }

    // MetadataTypeAttribute 将 Sys_InformationMetadata 标识为类
    //，以携带 Sys_Information 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_Information.Sys_InformationMetadata))]
    public partial class Sys_Information
    {

        // 通过此类可将自定义特性附加到
        //Sys_Information 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_InformationMetadata
        {

            // 元数据类不会实例化。
            private Sys_InformationMetadata()
            {
            }
            public int InformationID { get; set; }
           [Display(Name = "标题", Description = "不能为空值")]
            [Required(ErrorMessage = "不能为空！")]
            public string Title { get; set; }
           [Display(Name = "公告内容", Description = "不能为空值")]
            [Required(ErrorMessage = "不能为空！")]
            public string Information { get; set; }

            public string ToUser { get; set; }
           [Display(Name = "发布机构", Description = "不能为空值")]
            [Required(ErrorMessage = "请选择发布机构！")]
            public byte InstitutionID { get; set; }

           public Nullable<bool> SendSMS { get; set; }
           public Nullable<bool> SendEmail { get; set; }
           public Nullable<bool> IsNotice { get; set; }
            public DateTime CreateTime { get; set; }

            public int CreateUserID { get; set; }
            public string Uri { get; set; }
           
        }
    }

    // MetadataTypeAttribute 将 Sys_InformationDetailMetadata 标识为类
    //，以携带 Sys_InformationDetail 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_InformationDetail.Sys_InformationDetailMetadata))]
    public partial class Sys_InformationDetail
    {

        // 通过此类可将自定义特性附加到
        //Sys_InformationDetail 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_InformationDetailMetadata
        {

            // 元数据类不会实例化。
            private Sys_InformationDetailMetadata()
            {
            }
            [Key]
            public int DetailID { get; set; }

            public int InformationID { get; set; }

            public Nullable<DateTime> ReceiveDateTime { get; set; }

            public Nullable<int> Status { get; set; }

            public Sys_Information Sys_Information { get; set; }

            public Nullable<int> ToUserID { get; set; }

            public Nullable<DateTime> ViewDateTime { get; set; }
        }
    }

    [MetadataTypeAttribute(typeof(spGetInformationByToUserID_Result.spGetInformationByToUserID_ResultMetadata))]
    public partial class spGetInformationByToUserID_Result
    {

        // 通过此类可将自定义特性附加到
        //spGetModuleByRoleID_Result 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class spGetInformationByToUserID_ResultMetadata
        {

            // 元数据类不会实例化。
            private spGetInformationByToUserID_ResultMetadata()
            {
            }
            #region 基元属性
            [Key]
            public int DetailID { get; set; }
            public Nullable<int> ToUserID { get; set; }
            public Nullable<int> Status { get; set; }
            public Nullable<DateTime> ReceiveDateTime { get; set; }
            public Nullable<DateTime> ViewDateTime { get; set; }
            public int InformationID { get; set; }
            public string Title { get; set; }
            public string Information { get; set; }
            public string ToUser { get; set; }
            public Nullable<byte> InstitutionID { get; set; }
            public string Uri { get; set; }
            public Nullable<bool> SendSMS { get; set; }
            public Nullable<bool> SendEmail { get; set; }
            public Nullable<int> CreateUserID { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            #endregion
        }
    }
    #region 地域信息表定义

    // The MetadataTypeAttribute identifies Sys_RegionMetadata as the class
    // that carries additional metadata for the Sys_Region class.
    [MetadataTypeAttribute(typeof(Sys_ReferenceNumber.Sys_ReferenceNumberMetadata))]
    public partial class Sys_ReferenceNumber
    {

        // This class allows you to attach custom attributes to properties
        // of the Sys_Region class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_ReferenceNumberMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private Sys_ReferenceNumberMetadata()
            {
            }
            [Display(Name = "说明")]
            public string Description { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }

            public Nullable<short> ParentID { get; set; }

            [Display(Name = "文好")]
            public short ReferenceID { get; set; }

            [Display(Name = "简称")]
            public string ShortName { get; set; }

            public int CreateUserID { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

        }
    }
#endregion

    #region 职位
    // MetadataTypeAttribute 将 Sys_PositionMetadata 标识为类
    //，以携带 Sys_Position 类的其他元数据。
    [MetadataTypeAttribute(typeof(Sys_Position.Sys_PositionMetadata))]
    public partial class Sys_Position
    {

        // 通过此类可将自定义特性附加到
        //Sys_Position 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class Sys_PositionMetadata
        {

            // 元数据类不会实例化。
            private Sys_PositionMetadata()
            {
            }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUserID { get; set; }

            [Display(Name = "部门")]
            public string DepartmentID { get; set; }

            [Display(Name = "说明")]
            public string Description { get; set; }

            [Display(Name = "名称", Description = "不能为空值")]
            [CustomValidation(typeof(DataValidator), "IsNameValid", ErrorMessage = "不能含有标点")]
            [Required(ErrorMessage = "不能为空值")]
            public string Name { get; set; }

            public EntityCollection<Pers_PositionChange> Pers_PositionChange { get; set; }

            public short PositionID { get; set; }

            [Display(Name = "排序")]
            public Nullable<short> Sort { get; set; }
        }
    }
#endregion

    // MetadataTypeAttribute 将 BankAccountMetadata 标识为类
    //，以携带 BankAccount 类的其他元数据。
    [MetadataTypeAttribute(typeof(BankAccount.BankAccountMetadata))]
    public partial class BankAccount
    {

        // 通过此类可将自定义特性附加到
        //BankAccount 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class BankAccountMetadata
        {

            // 元数据类不会实例化。
            private BankAccountMetadata()
            {
            }

            public int AccountID { get; set; }
            [Display(Name = "开户人", Description = "不能为空值")]
            [Required(ErrorMessage = "请填写开户人姓名！")]
            public string AccountName { get; set; }
            [Display(Name = "银行账户", Description = "不能为空值")]
            [Required(ErrorMessage = "请填写银行账户！")]
            [RegularExpressionAttribute(@"^[0-9]\d{0,20}$",ErrorMessage="银行账户格式不正确，或是长度超出限制")]
            public string AccountNumber { get; set; }
            [Display(Name = "开户银行", Description = "不能为空值")]
            [Required(ErrorMessage = "请填写开户银行！")]
            public string AccountOpenBank { get; set; }

            public Nullable<DateTime> CreateTime { get; set; }

            public Nullable<int> CreateUser { get; set; }

            public int InstitutionID { get; set; }

            public Nullable<int> Status { get; set; }
        }
    }

    [MetadataTypeAttribute(typeof(spGetAccountByOrgID.spGetAccountByOrgIDMetadata))]
    public partial class spGetAccountByOrgID
    {
        internal sealed class spGetAccountByOrgIDMetadata
        {
            private spGetAccountByOrgIDMetadata()
            {
            }
            public Nullable<int> AccountID { get; set; }
            public string AccountInfo { get; set; }
        }
    }
    [MetadataTypeAttribute(typeof(spGetSys_MessageBoard_Result.spGetSys_MessageBoard_ResultMetadata))]
    public partial class spGetSys_MessageBoard_Result
    {
        internal sealed class spGetSys_MessageBoard_ResultMetadata
        {
            private spGetSys_MessageBoard_ResultMetadata() { }
            public int ID { get; set; }
            public Nullable<int> ModuleID { get; set; }
            public Nullable<int> ModuleItemID { get; set; }
            public string Creator { get; set; }
            public Nullable<DateTime> CreateTime { get; set; }
            public string Content { get; set; }
            public Nullable<int> ParentID { get; set; }
            public Nullable<DateTime> ImpCreTime { get; set; }
            public string ImpCreUser{ get; set; }
            public string ImpContent { get; set; }
            public string FilePath { get; set; }
        }
    }
}
