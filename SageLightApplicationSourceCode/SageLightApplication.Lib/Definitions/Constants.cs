namespace SageLightApplication.Lib.Definitions
{
    public static class Constants
    {
        /// <summary>
        /// 文件状态
        /// </summary>
        public enum FileStates
        {
            Display = 1,//显示
            PreUpload = 2,//准备上传
            Uploading = 3,//上传
            PreDownload = 4,//准备下载
            Downloading = 5,//下载
            PreDelete =6,//准备删除
            Deleting = 7,//删除
            Error = 8//错误
        }
         /// <summary>
        /// 目录或文件
        /// </summary>
        public enum DirectoryType
        { 
            Folder = 1,//文件夹
            File = 2//文件
        }

        /// <summary>
        /// 用户权限
        /// </summary>
        public enum UserPermission
        {   
            CanLook,//能够访问
            CanCreate,//能够创建
            CanModify,//能够修改
            CanDelete,//能够删除
            CanManage//能够管理
        }        

        /// <summary>
        /// 文件/文件夹管理
        /// </summary>
        public enum FileAction
        {
            BrowseDirectory = 1,//浏览文件夹及文件
            NewFolder = 2,//新建文件夹
            DeleteFolder = 3,//删除文件夹
            DeleteFile =4//删除文件
        }

        /// <summary>
        /// 定义多选窗口的Item类型
        /// </summary>
        public enum MultiSelectItemType
        {
            //用户
            User = 0,
            //角色分类
            Role = 1,
            //下一节点
            NextNode = 2,
            //职位
            Position = 3,
            //部门
            Organization = 4,
            //其他系统字典
            OtherDictionary = 5,
            //业务人员员
            SalesUser = 6,
            //客户及服务单位
            Customers = 7,
            //角色
            UserRole = 8,
            //带部门结构的用户
            UserByOrganization = 9,
            //大数据量搜索选择,比如: 合同、项目编号、渠道 客户及服务单位
            SingleForSearch = 10
        }

        /// <summary>
        /// 定义WorkFlow状态类型
        /// </summary>
        public enum WorkFlowOrientationType
        {
            //系统消息
            Vertical = 0,
            //即时通讯消息
            Horizontal = 1,
            //项目消息
            Snake = 2
        }

        /// <summary>
        /// 定义popMessage消息类型
        /// </summary>
        public enum PopMessageStyle
        {
            //系统消息
            System = 0,
            //即时通讯消息
            MSN = 1,
            //项目消息
            Poproject = 2
        }        

        /// <summary>
        /// 定义搜索分类类型
        /// </summary>
        public enum SearchConditionsStyle
        {
            //文件类型
            FileType = 0,
            //发布人
            CreateUser = 1,
            //文件大小
            FileSize = 2,
            //发布时间
            CreateTime = 3
        }

        /// <summary>
        /// 定义工具栏点击事件类型
        /// </summary>
        public enum ToolbarAction
        { 
            Create,
            Modify,
            Save,
            Delete,
            Cancel,
            Search,
            Refresh,
            Print,
            Export,
            Back,
            Start,
            Goto, 
            BBS
        }
        /// <summary>
        /// 定义服务类型
        /// </summary>
        public enum ServerType
        {
            Project = 0,
            Business = 1,
            PayableInfo=2,
            InvoiceInfo=3,
            ReceviceInfo=4,
            CompleteProject=5
        }

        /// <summary>
        /// 操作类型
        /// </summary>
        public enum OperationType
        {
            Login = 0,
            Search = 1,
            Create = 2,
            Modify = 3,
            Delete = 4,
            Manage = 5,
            UpLoad = 6,
            DownLoad = 7
        }

        /// <summary>
        /// 日志类型
        /// </summary>
        public enum LogSystemType
        {
            ErrorLog = 0,
            MessageLog = 1,
            MailLog =2,
            OperationLog = 3
        }

        /// <summary>
        /// 回款状态
        /// </summary>
        public enum ReceivedPaymentsStatus
        {   //无回款
            NoReceivedPayments=2,
            //有回款
            HasReceivedPayments=1,
            //回款完成
            CompleteReceivedPayments=3
        }

        /// <summary>
        /// 结算状态
        /// </summary>
        public enum BalanceAccountStatus
        {
            IsBalanceAccount=1,
            NotBalanceAccount=0
        }

    }
}
