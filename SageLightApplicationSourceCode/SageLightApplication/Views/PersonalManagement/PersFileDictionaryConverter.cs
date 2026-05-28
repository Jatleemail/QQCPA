using System;
using System.Linq;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Views;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Windows.Shapes;

namespace SageLightApplication.Views.PersonalManagement
{
    public class PersFileDictionaryConverter
    {
        //新建目录完成
        public delegate void NewFolderCompleteHandler(object sender, UpdateFolderCompleteEventArgs e);
        public static event NewFolderCompleteHandler NFolderComplete;
        //删除目录完成
        public delegate void DeleteFolderCompleteHandler(object sender, UpdateFolderCompleteEventArgs e);
        public static event DeleteFolderCompleteHandler DFolderComplete;
        //修改目录完成
        public delegate void ModifyFolderCompleteHandler(object sender, UpdateFolderCompleteEventArgs e);
        public static event ModifyFolderCompleteHandler MFolderComplete;

        //记录文件夹ID和文件夹名称的对应关系
        private static Dictionary<string, string> _folderNames = new Dictionary<string, string>();
        //记录正在操作的Pers_FileDictionary
        private static Pers_FileDictionary _tempFileDictionary;

        public static Dictionary<string, string> FolderNames
        {
            get { return _folderNames; }
            set { _folderNames = value;}
        }

        //访问数据库的RIA服务
       // private static SystemDomainContext _pdc = new SystemDomainContext();

        //访问数据库的RIA服务
        private static PersonnelDomainContext _pdc = new PersonnelDomainContext();

        public static void NewFolderToDB(string fileType, string folderName, int ParentID, byte Level)
        {
            try
            {
                Pers_FileDictionary tempfd = new Pers_FileDictionary();
                tempfd.FileType = fileType;
                tempfd.Name = folderName;
                tempfd.Level = Level;

                if (ParentID > 0)
                {
                    tempfd.ParentID = ParentID;
                }
                _pdc.Pers_FileDictionaries.Add(tempfd);

                List<Pers_FileDictionary> q = _pdc.Pers_FileDictionaries.Where(c => c.PersFileDictionaryID == ParentID).ToList();
                if (q.Count > 0)
                {
                    //q[0].isHaveSun = true;
                }

                _pdc.SubmitChanges(NewFolderDBCallBack, null);
            }
            catch (Exception ex)
            {
                _pdc.RejectChanges();
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //数据库数据回调函数
        private static void NewFolderDBCallBack(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {

                if (submitOperation.IsComplete)
                {
                    if (submitOperation.HasError)
                    {
                        _pdc.RejectChanges();
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        List<Pers_FileDictionary> tempfds = _pdc.Pers_FileDictionaries.ToList();
                        Pers_FileDictionary tempfd = tempfds[tempfds.Count - 1];
                        if (tempfd.PersFileDictionaryID > 0)
                        {
                            //向字典中加入新增的目录信息
                            _folderNames.Add(tempfd.PersFileDictionaryID.ToString(), tempfd.Name);

                            if (NFolderComplete != null)
                            {
                                NFolderComplete(null, new UpdateFolderCompleteEventArgs(tempfd.PersFileDictionaryID.ToString()));
                            }
                        }
                    }
                }
                else if (submitOperation.HasError)
                {
                    _pdc.RejectChanges();
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        public static void DelFolderToDB(int fileDictionaryID)
        {
            try
            {
                Pers_FileDictionary tempfd = new Pers_FileDictionary();

                if (fileDictionaryID > 0)
                {
                    tempfd.ParentID = fileDictionaryID;
                }

                List<Pers_FileDictionary> q = _pdc.Pers_FileDictionaries.Where(c => c.PersFileDictionaryID == fileDictionaryID).ToList();
                if (q.Count > 0)
                {
                    int tempint = 0;
                    string tempstr = string.Empty;
                    _tempFileDictionary = new Pers_FileDictionary();

                    tempint = q[0].PersFileDictionaryID;
                    tempstr = q[0].FileType;
                    _tempFileDictionary.PersFileDictionaryID = tempint;
                    _tempFileDictionary.FileType = tempstr;

                    _pdc.Pers_FileDictionaries.Remove(q[0]);
                }

                _pdc.SubmitChanges(DelFolderDBCallBack, null);
            }
            catch (Exception ex)
            {
                _pdc.RejectChanges();
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //删除数据库数据回调函数
        private static void DelFolderDBCallBack(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {

                if (submitOperation.IsComplete)
                {
                    if (submitOperation.HasError)
                    {
                        _pdc.RejectChanges();
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        //删除字典中的目录信息 
                        _folderNames.Remove(_tempFileDictionary.PersFileDictionaryID.ToString());

                        if (DFolderComplete != null)
                        {
                            DFolderComplete(null, new UpdateFolderCompleteEventArgs(_tempFileDictionary.PersFileDictionaryID.ToString()));
                        }
                    }

                }
                else if (submitOperation.HasError)
                {
                    _pdc.RejectChanges();
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        public static void ModifyFolderToDB(string folderName, int fileDictionaryID)
        {
            try
            {
                Pers_FileDictionary tempfd = new Pers_FileDictionary();

                if (fileDictionaryID > 0)
                {
                    tempfd.ParentID = fileDictionaryID;
                }

                List<Pers_FileDictionary> q = _pdc.Pers_FileDictionaries.Where(c => c.PersFileDictionaryID == fileDictionaryID).ToList();
                if (q.Count > 0)
                {
                    int tempint = 0;
                    string tempstr = string.Empty;
                    _tempFileDictionary = new Pers_FileDictionary();

                    tempint = q[0].PersFileDictionaryID;
                    tempstr = q[0].FileType;
                    _tempFileDictionary.PersFileDictionaryID = tempint;
                    _tempFileDictionary.FileType = tempstr;

                    q[0].Name = folderName;

                    _tempFileDictionary.Name = folderName;
                }

                _pdc.SubmitChanges(ModifyFolderDBCallBack, null);
            }
            catch (Exception ex)
            {
                _pdc.RejectChanges();
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //修改数据库数据回调函数
        private static void ModifyFolderDBCallBack(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {

                if (submitOperation.IsComplete)
                {
                    if (submitOperation.HasError)
                    {
                        _pdc.RejectChanges();
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        //修改字典中的目录信息 
                        if (_folderNames.ContainsKey(_tempFileDictionary.PersFileDictionaryID.ToString()))
                        {
                            _folderNames[_tempFileDictionary.PersFileDictionaryID.ToString()] = _tempFileDictionary.Name;
                        }

                        if (MFolderComplete != null)
                        {
                            MFolderComplete(null, new UpdateFolderCompleteEventArgs(_tempFileDictionary.PersFileDictionaryID.ToString()));
                        }
                    }
                }
                else if (submitOperation.HasError)
                {
                    _pdc.RejectChanges();
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        /// <summary>
        /// 根据ID获取目录名称
        /// </summary>
        /// <param name="FolderID">类型+ID</param>
        /// <returns></returns>
        public static string GetFolderByID(string FolderID)
        {
            string result = string.Empty;

            if (_folderNames.ContainsKey(FolderID))
            {
                result = _folderNames[FolderID];
            }
            else
            {
                result = FolderID;
            }

            return result;
        }

        /// <summary>
        /// 从数据库读取数据
        /// </summary>
        public static void GetFileDictionaryData()
        {
            _folderNames.Clear();

            _folderNames.Add("ServicePersonal", "个人体系");

            LoadOperation<Pers_FileDictionary> query = _pdc.Load(_pdc.GetPers_FileDictionaryQuery());

            query.Completed += (sender, e) =>
            {
                try
                {
                    List<Pers_FileDictionary> _fileDictionaryMenu = new List<Pers_FileDictionary>();
                    IList<Pers_FileDictionary> result = new List<Pers_FileDictionary>(((LoadOperation<Pers_FileDictionary>)sender).Entities);

                    foreach (Pers_FileDictionary item in result)
                    {
                        _fileDictionaryMenu.Add(item);
                    }

                    if (_fileDictionaryMenu.Count >= 1)
                    {
                        InitFileDictionaryMenuData(_fileDictionaryMenu, "ServicePersonal");
                    }

                }
                catch (Exception ex)
                {
                    ErrorWindow.CreateNew(ex.Message);
                }
            };
        }
        //获取文件目录ID对应名称
        private static void InitFileDictionaryMenuData(List<Pers_FileDictionary> MenuList, string folderType)
        {
            if (MenuList.Count >= 1)
            {
                foreach (Pers_FileDictionary root in MenuList)
                {
                    _folderNames.Add(root.PersFileDictionaryID.ToString(), root.Name);
                }
            }
        }
    }

    /// <summary>
    /// 文件夹改变Args
    /// </summary>
    public class UpdateFolderCompleteEventArgs : EventArgs
    {
        private string _newFolderName;

        public string NewFolderName
        {
            get { return _newFolderName; }
            set { _newFolderName = value; }
        }

        public UpdateFolderCompleteEventArgs(string newFolderName)
        {
            NewFolderName = newFolderName;
        }
    }
    
}
