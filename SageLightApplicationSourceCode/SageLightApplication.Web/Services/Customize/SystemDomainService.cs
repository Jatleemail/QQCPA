
namespace SageLightApplication.Web.Services
{
    using System;
    using System.Collections.Generic;
    using System.Data.Objects;
    using System.Linq;
    using System.ServiceModel.DomainServices.EntityFramework;
    using System.ServiceModel.DomainServices.Server;
    using SageLightApplication.Web.Models;
    using SageLightApplication.Web.Helper;
using System.Runtime.InteropServices;
    using SageLightApplication.Web.MessageSystem;
    using System.Configuration;
    using SageLightApplication.Lib.Definitions;
    using System.Data;


    // 使用 SageLightDBEntities 上下文实现应用程序逻辑。
    // TODO: 将应用程序逻辑添加到这些方法中或其他方法中。
    // TODO: 连接身份验证(Windows/ASP.NET Forms)并取消注释以下内容，以禁用匿名访问
    //还可考虑添加角色，以根据需要限制访问。
    // [RequiresAuthentication]    
    public partial class SystemDomainService : LinqToEntitiesDomainService<SageLightDBEntities>
    {
       
         //给用户发送消息
        [Invoke]
        public void Sys_SendSMS(string message,string userName,string title, string[] mobiles) 
        {
            string strFormat = ConfigurationManager.AppSettings["InformationMessage"].ToString();
           message=string.Format(strFormat, userName, title, message);
            SMSSystem.Instance.SMSSendMessage(message, mobiles);
        }

        [Invoke]
        public void Sys_SendInformationEmail(string title,string userName,string messageStr,string[] mailAddress)
        {
            MailSystem.Instance.MailSendInfomationMessage(title, userName, messageStr, mailAddress);
        }
        private static List<UserUSBTokenValidate> ValidateUsers = new List<UserUSBTokenValidate>();
        /// <summary>
        /// 获得系统菜单数据
        /// </summary>
        /// <param name="RoleIDs"></param>
        /// <returns></returns>
        public List<Sys_Module> GetSystemMenu(IEnumerable<Int16> RoleIDs)
        {
            List<Sys_Module> result = new List<Sys_Module>();
            //获得指定角色的模块
            Dictionary<string, bool[]> dicModulePermission = GetModuleDictionary(RoleIDs);

            List<Sys_Module> query = this.ObjectContext.Sys_Module.Where(c => c.isListMenu == true).OrderBy(e => e.Sort).ToList<Sys_Module>();
            foreach (Sys_Module sm in query)
            {
                if ((bool)sm.isPublic)
                    result.Add(sm);
                else
                {
                    if (dicModulePermission.ContainsKey(sm.ModuleID))
                    {
                        if ((bool)dicModulePermission[sm.ModuleID].GetValue(0))
                        {
                            result.Add(sm);
                        }
                    }
                }
            }
            return result;
        }

        /// <summary>
        /// 获取任意状态用户
        /// </summary>
        /// <returns></returns>
        public IQueryable<Sys_User> GetAnyStatusUser(int userStatus)
        {
            return this.ObjectContext.Sys_User.Where(c => c.Status == userStatus);
        }

        //public IQueryable<Sys_User> GetAllUsers(string Name, string OrganizationID, short Status, int CurrentUserID, bool IsSupperUser)
        //{
        //    return this.ObjectContext.spgetall(Name, OrganizationID, Status, CurrentUserID, false);
        //}

        /// <summary>
        /// 取消身份锁绑定
        /// </summary>
        /// <param name="userID"></param>
        /// <returns></returns>
        [Invoke]
        public bool KillUSBTokenByUserID(int userID)
        {
            bool result = false;

            if (this.ObjectContext.Sys_USBToken.Any(c => c.UserID == userID))
            {
                Sys_USBToken tempsu = this.ObjectContext.Sys_USBToken.Single(c => c.UserID == userID);
                tempsu.USBToken = null;
                this.ObjectContext.SaveChanges();
                result = true;
            }
            else
            {
                result = true;
            }

            return result;
        }


        public IQueryable<Sys_User> GetUserByStatus(Int16 status) 
        {
            return this.ObjectContext.Sys_User.Where(c=>c.Status==status);
        }
        /// <summary>
        /// 设置一个新的随机Token
        /// </summary>
        /// <param name="userID"></param>
        /// <returns></returns>
        [Invoke]
        public string SetNewUSBTokenByUserID(int userID)
        {
            string result = null;

            if (this.ObjectContext.Sys_USBToken.Any(c => c.UserID == userID))
            {
                Sys_USBToken tempsu = this.ObjectContext.Sys_USBToken.Single(c => c.UserID == userID);
                string tempstr = Guid.NewGuid().ToString();
                tempsu.USBToken = tempstr;
                result = tempstr;
            }
            else
            {
                Sys_USBToken tempsu = new Sys_USBToken();
                string tempstr = Guid.NewGuid().ToString();
                tempsu.USBToken = tempstr;
                tempsu.UserID = userID;
                InsertSys_USBToken(tempsu);
                result = tempstr;
            }

            this.ObjectContext.SaveChanges();

            return result;
        }

        /// <summary>
        /// 准备验证身份锁，获取随机码
        /// </summary>
        /// <param name="userID"></param>
        /// <returns></returns>
        [Invoke]
        public byte[] GetRandomByUserID(int userID)
        {
            UserUSBTokenValidate temputv = new UserUSBTokenValidate();
            USBToken_Result temputr = new USBToken_Result();
            Sys_USBToken tempsu;
            if (this.ObjectContext.Sys_USBToken.Any(c => c.UserID == userID))
            {
                tempsu = this.ObjectContext.Sys_USBToken.SingleOrDefault(c => c.UserID == userID);
                if (tempsu.USBToken != null)
                {
                    temputv.UserID = tempsu.UserID;
                    temputv.Random = USBTokenModule.Instance.GetRandom();
                    temputr = USBTokenModule.Instance.GetMD5Random(temputv.Random, tempsu.USBToken);
                    if (temputr.ErrorID == null)
                    {
                        temputv.MD5Resule = (byte[])temputr.Result;
                    }

                    if (ValidateUsers.Any(c => c.UserID == userID))
                    {
                        UserUSBTokenValidate tempv = ValidateUsers.Single(c => c.UserID == userID);
                        tempv.Random = temputv.Random;
                        tempv.MD5Resule = temputv.MD5Resule;

                    }
                    else
                    {
                        ValidateUsers.Add(temputv);
                    }
                }
                else
                {
                    //没有锁定身份锁
                    temputv.Random = new byte[1];
                }
            }
            else
            {
                //没有锁定身份锁
                temputv.Random = new byte[1];
            }

            return temputv.Random;
        }

        /// <summary>
        /// 验证用户身份锁
        /// </summary>
        /// <param name="userID"></param>
        /// <param name="MD5Result"></param>
        /// <returns></returns>
        [Invoke]
        public bool ValidateUserUSBToken(int userID,byte[] MD5Result)
        {
            bool result = false;
            if (MD5Result != null)
            {
                if (MD5Result.Length == 16)
                {
                    if (ValidateUsers.Any(c => c.UserID == userID))
                    {
                        UserUSBTokenValidate tempv = ValidateUsers.Single(c => c.UserID == userID);
                        if (tempv.MD5Resule != null)
                        {
                            if (tempv.MD5Resule.Length == 16)
                            {
                                bool tempEquals = true;
                                for (int i = 0; i < 16; i++)
                                {
                                    if (tempv.MD5Resule[i] != MD5Result[i])
                                    {
                                        tempEquals = false;
                                    }
                                }
                                if (tempEquals)
                                {
                                    result = true;
                                }
                            }
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// 根据登录名获得用户信息
        /// </summary>
        /// <param name="LoginName"></param>
        /// <returns></returns>
        public IQueryable<Sys_User> GetUserByLoginName(string LoginName)
        {
            try
            {
                RY3_RockeyModel_X86 tempRY3 = new RY3_RockeyModel_X86();
                RY3_Result tempresult = new RY3_Result();//tempRY3.IsAuthorizationDeadline();
                if (tempresult.ErrorID != null)
                {
                    string tempstr = RY3_DEFINE.Instance.GetErrorName((uint)tempresult.ErrorID);
                }
                tempresult.Result = true;
                if ((bool)tempresult.Result)
                {
                    return this.ObjectContext.Sys_User.Where(c => c.LoginName == LoginName);
                }
                else
                {
                    return this.ObjectContext.Sys_User.Where(c => c.LoginName == null);
                }
            }
            catch (System.Exception ex)
            {
                LogSystem.LogSystem.WriteErrorLog(ex.Message, Constants.LogSystemType.ErrorLog, 0);
                return this.ObjectContext.Sys_User.Where(c => c.LoginName == null);
            }
        }

        /// <summary>
        /// 根据用户ID获得用户信息
        /// </summary>
        /// <param name="userID"></param>
        /// <returns></returns>
        public List<Sys_User> GetUserByUserID(List<int> UserIDs)
        {
            List<Sys_User> result =new List<Sys_User>();
            foreach (int userID in UserIDs)
            {
              
                var tempResult = this.ObjectContext.Sys_User.Where(c => c.UserID == userID);
                result.AddRange(tempResult.ToList());
                
            }
            return result;
        }

        /// <summary>
        /// 根据用户编号获得角色编号
        /// </summary>
        /// <param name="UserID"></param>
        /// <returns></returns>
        public List<Int16> GetUserRoleByUserID(int UserID)
        {
            return this.ObjectContext.Sys_UserRole.Where(c => c.UserID == UserID).Select(r=>r.RoleID).ToList();
        }

        /// <summary>
        /// 根据角色编号获得用户编号
        /// </summary>
        /// <param name="RoleID"></param>
        /// <returns></returns>
        [Invoke]
        public List<int> GetUserIDsByRoleID(Int16 RoleID)
        {
            return this.ObjectContext.Sys_UserRole.Where(c => c.RoleID == RoleID).Select(r => r.UserID).ToList();
        }
        /// <summary>
        /// 根据id获取模块实体
        /// </summary>
        /// <param name="moduleID"></param>
        /// <returns></returns>
        [Invoke]
        public Sys_Module GetSys_ModuleByID(string moduleID)
        {
            return this.ObjectContext.Sys_Module.SingleOrDefault(c => c.ModuleID == moduleID);
        }
        /// <summary>
        /// 根据角色编号获得模块权限信息
        /// </summary>
        /// <param name="RoleIDs"></param>
        /// <returns></returns>
        public List<string> GetModuleByRoleID(IEnumerable<Int16> RoleIDs)
        {
            List<string> list = new List<string>();
            foreach (KeyValuePair<string, bool[]> item in GetModuleDictionary(RoleIDs))
            { 
                list.Add(item.Key.ToString() + ":"+ BoolArrayToString(item.Value));
            }
            return list;
        }

        /// <summary>
        /// 获得模块字典信息
        /// </summary>min
        /// <param name="RoleIDs"></param>
        /// <returns></returns>
        private Dictionary<string, bool[]> GetModuleDictionary(IEnumerable<Int16> RoleIDs)
        {
            Dictionary<string, bool[]> dicModulePermission = new Dictionary<string, bool[]>();
            var query = from c in this.ObjectContext.Sys_RoleModule.ToList()
                        where (RoleIDs.Contains(c.RoleID))
                        select c;

            foreach (Sys_RoleModule roleModule in query)
            {
                if (dicModulePermission.ContainsKey(roleModule.ModuleID))
                {
                    //权限字典中包含此模块信息
                    bool[] boolArray = dicModulePermission[roleModule.ModuleID];
                    for (int i = 0; i < boolArray.Length; i++)
                    {
                        if (!boolArray[0] && roleModule.CanLook != null)
                        {
                            if ((bool)roleModule.CanLook)
                                boolArray[0] = true;
                        }
                        else
                            boolArray[0] = true;

                        if (!boolArray[1] && roleModule.CanCreate != null)
                        {
                            if ((bool)roleModule.CanCreate)
                                boolArray[1] = true;
                        }
                        else
                            boolArray[1] = true;

                        if (!boolArray[2] && roleModule.CanModify != null)
                        {
                            if ((bool)roleModule.CanModify)
                                boolArray[2] = true;
                        }
                        else
                            boolArray[2] = true;

                        if (!boolArray[3] && roleModule.CanDelete != null)
                        {
                            if ((bool)roleModule.CanDelete)
                                boolArray[3] = true;
                        }
                        else
                            boolArray[3] = true;

                        if (!boolArray[4] && roleModule.CanManage != null)
                        {
                            if ((bool)roleModule.CanManage)
                                boolArray[4] = true;
                        }
                        else
                            boolArray[4] = true;
                    }
                }
                else
                {
                    //权限字典未包含此模块信息
                    if (roleModule.CanCreate == null)
                    {
                        roleModule.CanCreate = false;
                    }
                    bool[] boolArray = new bool[] { 
                        roleModule.CanLook.GetValueOrDefault(), 
                        (roleModule.CanCreate) == null?false:(bool)roleModule.CanCreate, 
                        roleModule.CanModify==null?false:(bool)roleModule.CanModify, 
                        roleModule.CanDelete==null?false:(bool)roleModule.CanDelete, 
                        roleModule.CanManage==null?false:(bool)roleModule.CanManage };
                    dicModulePermission.Add(roleModule.ModuleID, boolArray);
                }
            }
            return dicModulePermission;
        }

        /// <summary>
        /// 布尔数组输出字符串
        /// </summary>
        /// <param name="items"></param>
        /// <returns></returns>
        private string BoolArrayToString(bool[] items)
        { 
            string str = string.Empty;
            for(int i=0;i<items.Count();i++)
            {
                str += items[i] ? "1":"0";
            }
            return str;
        }

        /// <summary>
        /// 获取系统数据字典信息
        /// </summary>
        /// <returns></returns>
        public IQueryable<Sys_Dictionary> GetSystemDictionary()
        {
            return this.ObjectContext.Sys_Dictionary.OrderBy(e => e.Sort);
        }

        /// <summary>
        /// 根据数据表和类型获取数据字典信息
        /// </summary>
        /// <param name="TabelName"></param>
        /// <param name="TypeName"></param>
        /// <returns></returns>
        public IEnumerable<string> GetSystemDictionaryByName(string TabelName, string TypeName)
        {
            return this.ObjectContext.Sys_Dictionary.Where(e => e.TableName== TabelName && e.Type == TypeName).OrderBy(e => e.Sort).Select(e => e.Name);
        }

        /// <summary>
        /// 获得文件字典信息
        /// </summary>
        /// <param name="Type">类型，参见数据库</param>
        /// <param name="Level"></param>
        /// <param name="ContainSuperior">是否包含上级信息</param>
        /// <returns></returns>
        public IQueryable<Sys_FileDictionary> GetFileDictionary(string Type,Int16 Level,bool ContainSuperior)
        {
            if (ContainSuperior) return this.ObjectContext.Sys_FileDictionary.Where(e => e.FileType == Type && e.Level <= Level).OrderBy(e => e.Sort);
            else return this.ObjectContext.Sys_FileDictionary.Where(e => e.FileType == Type && e.Level == Level).OrderBy(e => e.Sort);
        }

        /// <summary>
        /// 获得机构信息
        /// </summary>
        /// <returns></returns>
        public IQueryable<Sys_Institution> GetInstitution()
        {
            return this.ObjectContext.Sys_Institution.OrderBy(e => e.Sort);
        }

        /// <summary>
        /// 根据指定ID获得机构信息
        /// </summary>
        /// <param name="ID"></param>
        /// <returns></returns>
        public IQueryable<Sys_Institution> GetInstitutionByID(Int16 ID)
        {
            return this.ObjectContext.Sys_Institution.Where(e => e.InstitutionID == ID);
        }

        /// <summary>
        /// 根据指定角色名称获得用户信息
        /// </summary>
        /// <param name="roleName">角色名称</param>
        /// <returns></returns>
        public List<Sys_User> GetSys_UserByRole(string roleName)
        {
            List<Sys_User> listUser = new List<Sys_User>();
            var query = from c in this.ObjectContext.Sys_User 
                           join s in this.ObjectContext.Sys_UserRole 
                           on c.UserID equals s.UserID
                           join p in this.ObjectContext.Sys_Role
                           on s.RoleID equals p.RoleID
                        where p.Name == roleName
                       select c;
            listUser = query.ToList();
            return listUser;

        }

        /// <summary>
        /// 根据指定角色ID获得用户信息
        /// </summary>
        /// <param name="roleName">角色ID</param>
        /// <returns></returns>
        public List<Sys_User> GetSys_UserByRoleID(List<int> roleID)
        {
            List<Sys_User> listUser = new List<Sys_User>();
            foreach (int i in roleID)
            {
                var query = from c in this.ObjectContext.Sys_User
                            join s in this.ObjectContext.Sys_UserRole
                            on c.UserID equals s.UserID
                            join p in this.ObjectContext.Sys_Role
                            on s.RoleID equals p.RoleID
                            where p.RoleID == i
                            select c;
                foreach (Sys_User user in query.ToList())
                {
                    listUser.Add(user);
                }
            }
            return listUser;
        }

        /// <summary>
        /// 根据指定角色ID列表获得用户信息
        /// </summary>
        /// <param name="roleList"></param>
        /// <returns></returns>
        public List<Sys_User> GetSys_UserByRoleIDList(int[] roleList)
        {
            List<Sys_User> listUser = new List<Sys_User>();
            foreach (int i in roleList)
            {
                var query = from c in this.ObjectContext.Sys_User
                            join s in this.ObjectContext.Sys_UserRole
                            on c.UserID equals s.UserID
                            join p in this.ObjectContext.Sys_Role
                            on s.RoleID equals p.RoleID
                            where p.RoleID == i
                            select c;
                List<Sys_User> userlist = query.ToList();
                foreach (Sys_User user in userlist)
                {
                    listUser.Add(user);
                }
            }
            return listUser;
        }

        /// <summary>
        /// 获得组织信息
        /// </summary>
        /// <returns></returns>
        public IQueryable<Sys_Organization> GetOrganization()
        {
            return this.ObjectContext.Sys_Organization.OrderBy(e => e.Sort);
        }        

        /// <summary>
        /// 创建组织代码
        /// </summary>
        /// <param name="ParentID"></param>
        /// <returns></returns>
        [Invoke]
        public string CreateOrganizatoinID(string ParentID)
        {
            string maxID = this.ObjectContext.Sys_Organization.Where(c => c.ParentOrganizationID == ParentID).Max(c => c.OrganizationID);
            if (string.IsNullOrEmpty(maxID))
            {
                return ParentID + "001";
            }
            else
            {
                int subID =0;
                int.TryParse(maxID.Substring(ParentID.Length, 3), out subID);
                subID = subID + 1;
                return ParentID + subID.ToString().PadLeft(3, '0');
            }
        }

        /// <summary>
        /// 判断是否存在同名的项
        /// </summary>
        /// <param name="Type">Organization, Institution, User, Role,LoginName</param>
        /// <param name="Name"></param>
        /// <param name="ExceptionID"></param>
        /// <returns></returns>
        [Invoke]
        public bool HasSameNameItem(string Type, string Name, string ExceptionID)
        {
            bool result = false;
            int tempIntExceptionID;
            switch (Type.ToLower())
            {
                case "organization":
                    result = this.ObjectContext.Sys_Organization.Where(c => c.OrganizationID != ExceptionID).Any(c => c.Name == Name);
                    break;
                case "institution":
                    byte institutionID = byte.Parse(ExceptionID);
                    result = this.ObjectContext.Sys_Institution.Where(c => c.InstitutionID != institutionID).Any(c => c.Name == Name);
                    break;
                case "user":
                    int.TryParse(ExceptionID, out tempIntExceptionID);
                    result = this.ObjectContext.Sys_User.Where(c => c.UserID != tempIntExceptionID).Any(c => c.Name == Name);
                    break;
                case "loginname":
                    int.TryParse(ExceptionID, out tempIntExceptionID);
                    result = this.ObjectContext.Sys_User.Where(c => c.UserID != tempIntExceptionID).Any(c => c.LoginName == Name);
                    break;
                case "role":
                    Int16 roleID = Int16.Parse(ExceptionID);
                    result = this.ObjectContext.Sys_Role.Where(c => c.RoleID != roleID).Any(c => c.Name == Name);
                    break;
            }
            return result;
        }

        /// <summary>
        /// 根据多个条件判断是否存在同名的项
        /// </summary>
        /// <param name="Type">LoginNameAndUser</param>
        /// <param name="Name"></param>
        /// <param name="ExceptionID"></param>
        /// <returns></returns>
        [Invoke]
        public int HasSameNamesItem(string Type, string[] Names, string ExceptionID)
        {
            int result = 0;
            int tempIntExceptionID;
            string tempstr1;
            string tempstr2;
            switch (Type.ToLower())
            {
                case "loginnameanduser":
                    int.TryParse(ExceptionID, out tempIntExceptionID);
                    tempstr1 = Names[0];
                    tempstr2 = Names[1];
                    if (this.ObjectContext.Sys_User.Where(c => c.UserID != tempIntExceptionID).Any(c => c.LoginName == tempstr1))
                    {
                        result = 1;
                    }
                    if (result == 0)
                    {
                        if (this.ObjectContext.Sys_User.Where(c => c.UserID != tempIntExceptionID).Any(c => c.Name == tempstr2))
                        {
                            result = 2;
                        }
                    }
                    break;
            }
            return result;
        }

        /// <summary>
        /// 更新角色用户信息
        /// </summary>
        /// <param name="RoleID"></param>
        /// <param name="UserID"></param>
        /// <returns></returns>
        [Invoke]
        public bool SaveRoleUser(Int16 RoleID, string UserID,int CreateUserID)
        {            
            if (this.ObjectContext.spSaveUserRole(RoleID, UserID, CreateUserID) >= 1)
                return true;
            else
                return false;
        }

        /// <summary>
        /// 获得完整的权限模块表
        /// </summary>
        /// <param name="RoleID"></param>
        /// <returns></returns>
        [Query]
        public IQueryable<spGetModuleByRoleID_Result> GetRoleModuleByRoleID(Int16 RoleID)
        {            
            return this.ObjectContext.spGetModuleByRoleID(RoleID).AsQueryable();
        }
        [Invoke]
        public List<Sys_Information> Get_SysInfomationByID(int ID) 
        {
            return ObjectContext.Sys_Information.Where(c=>c.InformationID==ID).ToList();                
        }
        public IQueryable<Sys_Information> Get_SysInfomationByKey(int ID)
        {
            return ObjectContext.Sys_Information.Where(c => c.InformationID == ID).AsQueryable();   
        }
        public IQueryable<Sys_InformationDetail> GetSys_InformationDetailByID(int ID)
        {
            return ObjectContext.Sys_InformationDetail.Where(c => c.DetailID == ID).AsQueryable();
        }
        /// <summary>
        /// 查询我的消息，如果detailID为-1时，将查询所有，其他为查询相应的消息
        /// </summary>
        /// <param name="uID">用户ID</param>
        /// <param name="detailID">消息详细ID</param>
        /// <returns></returns>
        [Query]
        public IQueryable<spGetInformationByToUserID_Result> spGetInformationDetailByToUserID_Procedure(int uID, int detailID, int status)
        {
            return ObjectContext.spGetInformationByToUserID(uID, detailID, status).AsQueryable();
        }
       
        //获取字典信息
        //public IQueryable<Sys_Dictionary> Get_SysDictionaryInfo() 
        //{
        //    var temp = from a in ObjectContext.Sys_Dictionary
        //              select new 
        //              {
        //              a.TableName,
        //              a.Type,
        //              a.Name,
        //              a.DictionaryID
        //              };
        //    return temp.AsQueryable();
               
        //}
        #region 服务端加密锁
        //#region 定义api
        //private const string _dllName = @"..\..\SharedItems\Rockey3.dll";

        //[DllImport(_dllName)]
        //private static extern uint RY3_Find(string strVendorID, ref int iCount);

        //[DllImport(_dllName)]
        //private static extern uint RY3_Open(ref uint hHandle, int iIndex);

        //[DllImport(_dllName)]
        //private static extern uint RY3_VerifyDevPin(uint handle, string pInPin, ref int pRemainCount);

        //[DllImport(_dllName)]
        //private static extern uint RY3_Read(uint handle, int offset, byte[] pOutbuf, int len);

        //[DllImport(_dllName)]
        //private static extern uint RY3_Write(uint handle, int offset, string pInbuf, int len);

        //[DllImport(_dllName)]
        //private static extern uint RY3_ReadShare(uint handle, int offset, byte[] pbuf, int len);

        //[DllImport(_dllName)]
        //private static extern uint RY3_WriteShare(uint handle, int offset, byte[] pbuf, int len);

        //[DllImport(_dllName)]
        //private static extern uint RY3_LEDControl(uint handle, int flag);

        //[DllImport(_dllName)]
        //private static extern uint RY3_GetHardID(uint handle, byte[] pbuf);

        //[DllImport(_dllName)]
        //private static extern uint RY3_GetFreeSize(uint handle, ref int pSize);

        //[DllImport(_dllName)]
        //private static extern uint RY3_GenRandom(uint handle, int len_need, byte[] pOutbuf);

        //[DllImport(_dllName)]
        //private static extern uint RY3_ExecuteFile(uint handle, UInt16 FileID, byte[] pInBuf, int InSize, byte[] pOutBuf, ref int pOutSize);

        //[DllImport(_dllName)]
        //private static extern uint RY3_EraseAllFile(uint handle);

        //[DllImport(_dllName)]
        //private static extern uint RY3_MD5(uint handle, byte[] pBuf, int len, byte[] pMD5);

        //[DllImport(_dllName)]
        //private static extern uint RY3_SHA1(uint handle, byte[] pBuf, int len, byte[] pSHA1);


        //[DllImport(_dllName)]
        //private static extern uint RY3_Close(uint hHandle, bool bIsReset);

        ////
        ////设置时间限制
        ////value是32位UTC时间或者用户可用小时数，0表示没有限制
        ////policy=0表示使用UTC时间限制，policy=1表示限制用户可用小时数

        //[DllImport(_dllName)]
        //private static extern uint RY3_SetTimeLimit(uint handle, uint value, byte policy);

        ////获取时间限制
        ////DWORD WINAPI RY3_GetTimeLimit(RY_HANDLE handle,DWORD* value,BYTE* policy);
        //[DllImport(_dllName)]
        //private static extern uint RY3_GetTimeLimit(uint handle, ref uint value, ref byte policy);

        ////获得锁中当前时间
        //[DllImport(_dllName)]
        //private static extern uint RY3_GetRTCTime(uint handle, ref RY3_DateTime pRTC);
        //#endregion

        //private string _sVendorID = "B73D8794";
        //private string _sDef_PIN = "111111111111111111111111";
        //private byte[] _bHardID = new byte[16];
        //private byte[] _bVendorID = new byte[8];

        ///// <summary>
        ///// 检测是否有本公司加密狗
        ///// </summary>
        ///// <returns>RY3_Result.Result 为bool 表示是否成功</returns>
        //public RY3_Result WithRockey()
        //{
        //    RY3_Result result = new RY3_Result();
        //    bool resultbool = false;
        //    uint iRes = 0;
        //    int iCount = 0;

        //    //按VendorID查找Rockey3，VendorID为8个字节的字符串。
        //    //找到该VendorID的Rockey3的个数返回到iCount中。
        //    iRes = RY3_Find(_sVendorID, ref iCount);
        //    if (iRes == RY3_DEFINE.RY_SUCCESS)
        //    {
        //        if (iCount >= 1)
        //        {
        //            resultbool = true;
        //        }
        //    }
        //    else
        //    {
        //        result.ErrorID = iRes;
        //    }

        //    result.Result = resultbool;
        //    return result;
        //}

        ///// <summary>
        ///// 验证授权是否过期
        ///// </summary>
        ///// <returns>RY3_Result.Result 为bool 表示是否成功</returns>
        //public RY3_Result IsAuthorizationDeadline()
        //{
        //    RY3_Result result = new RY3_Result();
        //    bool resultbool = false;
        //    uint iRes = 0;
        //    uint hHandle = 0;
        //    int iCount = 0;
        //    uint value = 0;
        //    byte policy = 0;
        //    bool isopen = false;
        //    DateTime cos_date = DateTime.UtcNow;
        //    TimeSpan ts = new TimeSpan();

        //    //按VendorID查找Rockey3，VendorID为8个字节的字符串。
        //    //找到该VendorID的Rockey3的个数返回到iCount中。
        //    iRes = RY3_Find(_sVendorID, ref iCount);
        //    if (iRes != RY3_DEFINE.RY_SUCCESS)
        //    {
        //        result.ErrorID = iRes;
        //    }

        //    if (iRes == RY3_DEFINE.RY_SUCCESS && iCount>=1)
        //    {
        //        //打开Rockey3, 打开找到的第一把Rockey3。
        //        //第二个参数为打开相同VendorID的Rockey3的索引，从1开始。当只插入一把锁时，这里给1；当插入多把锁时，这里分别给1，2 ...，表示打开不同的Rockey3。
        //        iRes = RY3_Open(ref hHandle, 1);
        //        if (iRes != RY3_DEFINE.RY_SUCCESS)
        //        {
        //            result.ErrorID = iRes;
        //        }
        //        else
        //        {
        //            isopen = true;
        //        }
        //    }

        //    if (iRes == RY3_DEFINE.RY_SUCCESS)
        //    {
        //        //验证开发商PIN
        //        //iRes = RY3_VerifyDevPin(hHandle, _sDef_PIN, ref iCount);
        //        //if (iRes != RY3_DEFINE.RY_SUCCESS)
        //        //{
        //        //    result.ErrorID = iRes;
        //        //}

        //        //获得COS到期时间
        //        iRes = RY3_GetTimeLimit(hHandle, ref value, ref policy);
        //        if (iRes != RY3_DEFINE.RY_SUCCESS)
        //        {
        //            result.ErrorID = iRes;
        //        }
        //        else
        //        {
        //            //转换时间格式
        //            if (0 == policy)
        //            {
        //                ts = new TimeSpan(0, 0, (int)value);
        //                cos_date = new DateTime(1970, 1, 1) + ts;
        //            }
        //            else
        //            {
        //                //value 为剩余小时数
        //                if (value > 0)
        //                {
        //                    resultbool = true;
        //                }
        //            }
        //        }
        //    }

        //    if (iRes == RY3_DEFINE.RY_SUCCESS)
        //    {
        //        //加密锁内时间
        //        RY3_DateTime cos_time = new RY3_DateTime();
        //        iRes = RY3_GetRTCTime(hHandle, ref cos_time);
        //        if (iRes == RY3_DEFINE.RY_SUCCESS)
        //        {
                    
        //            DateTime rockeydate = new DateTime(
        //            year: cos_time.tm_year + 1900,
        //            month: cos_time.tm_mon + 1,
        //            day: cos_time.tm_mday,
        //            hour: cos_time.tm_hour,
        //            minute: cos_time.tm_min,
        //            second: cos_time.tm_sec);

        //            if (cos_date > rockeydate)
        //            {
        //                resultbool = true;
        //            }
        //        }
        //        else
        //        {
        //            result.ErrorID = iRes;
        //        }
        //    }

        //    if (isopen)
        //    {
        //        iRes = RY3_Close(hHandle, true);
        //        if (iRes != RY3_DEFINE.RY_SUCCESS)
        //        {
        //            result.ErrorID = iRes;
        //        }
        //    }

        //    result.Result = resultbool;
        //    return result;
        //}
        #endregion

        public IQueryable<Sys_Information> GetMyEntities(int PageSize, int CurrentPage)
        {
            if (CurrentPage <= 1)
                return this.ObjectContext.Sys_Information.Where(s => s.InformationID > 1 && s.IsNotice==true).OrderByDescending(e => e.CreateTime).Take(PageSize);
            else
                return this.ObjectContext.Sys_Information.Where(s => s.InformationID > 1 && s.IsNotice == true).OrderByDescending(e => e.CreateTime).Skip(PageSize * (CurrentPage - 1)).Take(PageSize);
        }

        [Invoke]
        public int GetEntityTotalPages(int PageSize)
        {
            return Int32.Parse(Math.Ceiling(Convert.ToDouble(this.ObjectContext.Sys_Information.Where(s => s.InformationID > 1).Count()) / Convert.ToDouble(PageSize)).ToString());
        }
        [Invoke]
        public void WriteErrorLog(string logMessage)
        {
            LogSystem.LogSystem.WriteErrorLog(logMessage.ToString(), (int)Constants.LogSystemType.ErrorLog, 0);
        }
        public IQueryable<Sys_MessageBoard> GetSys_MessageBoard()
        {
            return this.ObjectContext.Sys_MessageBoard;
        }

        public void InsertSys_MessageBoard(Sys_MessageBoard sys_MessageBoard)
        {
            if ((sys_MessageBoard.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_MessageBoard, EntityState.Added);
            }
            else
            {
                this.ObjectContext.Sys_MessageBoard.AddObject(sys_MessageBoard);
            }
        }

        public void UpdateSys_MessageBoard(Sys_MessageBoard currentSys_MessageBoard)
        {
            this.ObjectContext.Sys_MessageBoard.AttachAsModified(currentSys_MessageBoard, this.ChangeSet.GetOriginal(currentSys_MessageBoard));
        }

        public void DeleteSys_MessageBoard(Sys_MessageBoard sys_MessageBoard)
        {
            if ((sys_MessageBoard.EntityState != EntityState.Detached))
            {
                this.ObjectContext.ObjectStateManager.ChangeObjectState(sys_MessageBoard, EntityState.Deleted);
            }
            else
            {
                this.ObjectContext.Sys_MessageBoard.Attach(sys_MessageBoard);
                this.ObjectContext.Sys_MessageBoard.DeleteObject(sys_MessageBoard);
            }
        }
        public int GetMessageBoardCount(int ModuleId, int ItemID)
        {
            var outputParameter = new ObjectParameter("Result", typeof(int));
            this.ObjectContext.spGetMessageBoardCount(ItemID, ModuleId, outputParameter);
            return (int)outputParameter.Value;
        }
        [Invoke]
        public List<spGetSys_MessageBoard_Result> GetSys_MessageBoardByPager(int pageSize,int pagerCurrent,int moduleID,int moduleItemID)
        {
            return this.ObjectContext.spGetSys_MessageBoard(pageSize, pagerCurrent, moduleID, moduleItemID).ToList() ;
        }
       
        [Invoke]
        public void Sys_SendMessage(int projectID,string ProjectName,string ProjectNumber,string user,string content,int userID,bool isSMS, bool isMail, string uri)
        {
            string ms = GetBBSMessageInfo(user, content, ProjectName, ProjectNumber);
            if (isSMS)
            {
                SMSSystem.Instance.SMSSendMessage(ms, GetCellPhoneNumber(projectID));
            }
            if (isMail)
            {
                MailSystem.Instance.MailSendMessage(ms, ms, GetMailAddress(projectID));
            }
            SaveSys_Infomation(projectID,ProjectNumber, ms, userID, isSMS, isMail, uri);
        }
        [Invoke]
        public void Sys_SendMessageOld(string[] toUser, string userName, string title, bool isSMS, bool isMail, string uri, int userID)
        {
            string strFormat = ConfigurationManager.AppSettings["FileUploadMessage"].ToString();
            string message = string.Format(strFormat, userName, System.DateTime.Now, title);
            List<string> userIDs = toUser.ToList();
            if (userIDs.Count > 0)
            {
                if (isSMS)
                {
                    SMSSystem.Instance.SMSSendMessage(message, GetCellPhoneNumberByUserIDs(userIDs));
                }
                if (isMail)
                {
                    MailSystem.Instance.MailSendMessage(message, message, GetMailAddressByUserList(userIDs));
                }
            }
            SaveSys_InfomationOld(title, toUser, userName, message, isSMS, isMail, uri, userID);
        }
        [Invoke]
        public void Sys_SendSMSOld(string mess, string userIdArray)
        {
            string[] userIDArray = userIdArray.Split(',');
            if (userIDArray.Length > 0)
            {
                SMSSystem.Instance.SMSSendMessage(mess + "【全企】", GetCellPhoneNumberByUserIDs(userIDArray.ToList()));
            }
        }
        #region 发送消息
        //保存消息
        public void SaveSys_Infomation(int projectID, string projectNumber, string message, int userID, bool isSMS, bool isMail, string uri)
        {
            string userArray = GetUserArray(projectID);
            Sys_Information info = new Sys_Information();
            info.ToUser = userArray;
            info.Title = "评论：" + projectNumber;
            info.Information = message;
            info.SendEmail = isMail;
            info.SendSMS = isSMS;
            info.Uri = uri;
            info.CreateTime = DateTime.Now;
            info.CreateUserID = userID;
            string[] userarray = userArray.Split(',');
            for (int i = 0; i < userarray.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(userarray[i]) && Convert.ToInt32(userarray[i])!=0)
                {
                    Sys_InformationDetail detail = new Sys_InformationDetail();
                    detail.ToUserID = Convert.ToInt32(userarray[i]);
                    detail.Status = 0;
                    detail.InformationID = info.InformationID;
                    info.Sys_InformationDetail.Add(detail);
                }
            }
            ObjectContext.Sys_Information.AddObject(info);
            ObjectContext.SaveChanges();
        }
        /// <summary>
        /// 文件上传发送通知
        /// </summary>
        /// <param name="toUserStr">收信人</param>
        /// <param name="userName">发信人</param>
        /// <param name="fileName">文件名</param>
        /// <param name="isSMS">是否发送过短信</param>
        /// <param name="isMail">是否发送过邮件</param>
        /// <param name="uri">链接地址</param>
        /// <param name="userID">操作人</param>
        public void SaveSys_InfomationOld(string title,string[] toUser, string userName, string message, bool isSMS, bool isMail, string uri, int userID)
        {
            string toUserStr = string.Empty;
            for (int i = 0; i < toUser.Length; i++)
            {
                if (!string.IsNullOrEmpty(toUser[i]))
                {
                    if (i < toUser.Length - 1)
                    {
                        toUserStr += toUser[i] + ",";
                    }
                    else { toUserStr += toUser[i]; }
                }
            }
            Sys_Information info = new Sys_Information();
            info.ToUser = toUserStr;
            info.Title = title;
            info.Information = message;
            info.SendEmail = isMail;
            info.SendSMS = isSMS;
            info.Uri = uri;
            info.CreateTime = DateTime.Now;
            info.CreateUserID = userID;
            for (int i = 0; i < toUser.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(toUser[i]) && Convert.ToInt32(toUser[i]) != 0)
                {
                    Sys_InformationDetail detail = new Sys_InformationDetail();
                    detail.ToUserID = Convert.ToInt32(toUser[i]);
                    detail.Status = 0;
                    detail.InformationID = info.InformationID;
                    info.Sys_InformationDetail.Add(detail);
                }
            }
            ObjectContext.Sys_Information.AddObject(info);
            ObjectContext.SaveChanges();
        }
        [Invoke]
        public void SaveHasInfomation(int projectID,string title, string message, int userID)
        {
            string userArray = GetUserArray(projectID);
            Sys_Information info = new Sys_Information();
            info.ToUser = userArray;
            info.Title = title;
            info.Information = message;
            info.SendEmail = false;
            info.SendSMS = false;
            info.CreateTime = DateTime.Now;
            info.CreateUserID = userID;
            string[] userarray = userArray.Split(',');
            for (int i = 0; i < userarray.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(userarray[i]) && Convert.ToInt32(userarray[i]) != 0)
                {
                    Sys_InformationDetail detail = new Sys_InformationDetail();
                    detail.ToUserID = Convert.ToInt32(userarray[i]);
                    detail.Status = 0;
                    detail.InformationID = info.InformationID;
                    info.Sys_InformationDetail.Add(detail);
                }
            }
            ObjectContext.Sys_Information.AddObject(info);
            ObjectContext.SaveChanges();
        }
        public void SMSSendMessage(string ms, int ProjectID)
        {
            SMSSystem.Instance.SMSSendMessage(ms, GetCellPhoneNumber(ProjectID));
        }
        public void MailSendMessage(string title, string ms, int ProjectID)
        {
            MailSystem.Instance.MailSendMessage(title, ms, GetMailAddress(ProjectID));
        }
        //论坛消息内容
        private string GetBBSMessageInfo(string User, string Content, string ProjectName, string ProjectNumber)
        {
            string message = string.Empty;
            string strFormat = ConfigurationManager.AppSettings["BBSMessage"].ToString();
            message = string.Format(strFormat, User, ProjectName, ProjectNumber, Content);
            return message;
        }
        private string GetUserArray(int projectID)
        {
            Proj_BaseInfo proObject = (from a in ObjectContext.Proj_BaseInfo
                                       where a.ProjectID == projectID
                                       select a).FirstOrDefault();
            string returnStr = string.Empty;
            if (proObject.PMUserID != null && proObject.PMUserID != 0)
            {
                returnStr += proObject.PMUserID.ToString();
            }
            if (proObject.SalesUserID != null && proObject.SalesUserID != 0)
            {
                if (string.IsNullOrEmpty(returnStr))
                {
                    returnStr += proObject.SalesUserID.ToString();
                }
                else
                {
                    returnStr += "," + proObject.SalesUserID.ToString();
                }
            }
            if (proObject.AssistantUserIDs != null)
            {
                if (string.IsNullOrEmpty(returnStr))
                {
                    returnStr += proObject.AssistantUserIDs;
                }
                else
                {
                    returnStr += "," + proObject.AssistantUserIDs;
                }
            }
            return returnStr;
        }
        //获得手机号码
        private string[] GetCellPhoneNumber(int projectID)
        {
            Proj_BaseInfo proObject = (from a in ObjectContext.Proj_BaseInfo
                                       where a.ProjectID == projectID
                                       select a).FirstOrDefault();
            List<string> UserIDs = new List<string>();
            if (proObject.PMUserID != null && proObject.PMUserID != 0)
            {
                UserIDs.Add(proObject.PMUserID.ToString());
            }
            if (proObject.AssistantUserIDs != null)
            {
                string[] assUserIds = proObject.AssistantUserIDs.Split(',');
                if (assUserIds != null)
                {
                    UserIDs.AddRange(assUserIds);
                }
            }
            if (proObject.SalesUserID != null && proObject.SalesUserID != 0)
            {
                UserIDs.Add(proObject.SalesUserID.ToString());
            }
            string[] cell = GetCellPhoneNumberByUserIDs(UserIDs);
            return cell;
        }
        public string[] GetCellPhoneNumberByUserIDs(List<string> UserIDs)
        {
            string[] cell = new string[UserIDs.Count];
            for (int i = 0; i < UserIDs.Count; i++)
            {
                int userid = 0;
                int.TryParse(UserIDs[i], out userid);
                cell[i] = (from a in ObjectContext.Sys_User
                           where a.UserID == userid
                           select a.CellPhone).SingleOrDefault();
            }
            return cell;
        }
        //获得邮件地址
        private string[] GetMailAddress(int projectID)
        {
            Proj_BaseInfo proObject = (from a in ObjectContext.Proj_BaseInfo
                                       where a.ProjectID == projectID
                                       select a).FirstOrDefault();
            List<string> UserIDs = new List<string>();
            if (proObject.PMUserID != null && proObject.PMUserID != 0)
            {
                UserIDs.Add(proObject.PMUserID.ToString());
            }
            if (proObject.AssistantUserIDs != null)
            {
                string[] assUserIds = proObject.AssistantUserIDs.Split(',');
                if (assUserIds != null)
                {
                    UserIDs.AddRange(assUserIds);
                }
            }
            if (proObject.SalesUserID != null && proObject.SalesUserID != 0)
            {
                UserIDs.Add(proObject.SalesUserID.ToString());
            }
            string[] email = GetMailAddressByUserList(UserIDs);
            return email;
        }
        //获得邮件地址
        private string[] GetMailAddressByUserList(List<string> UserIDs)
        {
            string[] email = new string[UserIDs.Count];
            for (int i = 0; i < UserIDs.Count; i++)
            {
                int userid = 0;
                int.TryParse(UserIDs[i], out userid);
                email[i] = (from a in ObjectContext.Sys_User
                            where a.UserID == userid
                            select a.Email).SingleOrDefault();
            }
            return email;
        }
        #endregion

        private Lib.DataHelpers.CombinationFilterStr c_Filter = new Lib.DataHelpers.CombinationFilterStr();
        [Invoke]
        public List<spGetSys_InstitutionByCondition_Result> GetSys_InstitutionByCondition(int PageSize, int PageCurrent, bool isPager, List<string> filter)
        {
            string filterStr = c_Filter.GetFilterStr(filter);
            var result = this.ObjectContext.spGetSys_InstitutionByCondition(PageSize, PageCurrent, isPager, filterStr).ToList();
            return result;
        }
    }     

    public class UserUSBTokenValidate
    {
        public int UserID {get;set;}
        public byte[] Random {get;set;}
        public byte[] MD5Resule {get;set;}
    }
}