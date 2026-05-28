using System;
using System.Linq;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Views;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;

namespace SageLightApplication.Helpers
{
    public static class FileDictionaryConverter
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

        //记录正在操作的Sys_FileDictionary
        private static Sys_FileDictionary _tempFileDictionary;

        public static Dictionary<string, string> FolderNames
        {
            get { return _folderNames; }
            set { _folderNames = value; }
        }

        //访问数据库的RIA服务
        private static SystemDomainContext _sdc = new SystemDomainContext();

        public static void NewFolderToDB(string fileType, string folderName, int ParentID, byte Level)
        {
            try
            {
                Sys_FileDictionary tempfd = new Sys_FileDictionary();
                tempfd.FileType = fileType;
                tempfd.Name = folderName;
                tempfd.Level = Level;
               
                if (ParentID > 0)
                {
                    tempfd.ParentID = ParentID;
                }
                _sdc.Sys_FileDictionaries.Add(tempfd);

                List<Sys_FileDictionary> q = _sdc.Sys_FileDictionaries.Where(c => c.FileDictionaryID == ParentID).ToList();
                if (q.Count > 0)
                {
                    //q[0].isHaveSun = true;
                }

                _sdc.SubmitChanges(NewFolderDBCallBack, null);
            }
            catch (Exception ex)
            {
                _sdc.RejectChanges();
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
                        _sdc.RejectChanges();
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        List<Sys_FileDictionary> tempfds = _sdc.Sys_FileDictionaries.ToList();
                        Sys_FileDictionary tempfd = tempfds[tempfds.Count - 1];
                        if (tempfd.FileDictionaryID > 0)
                        {
                            //向字典中加入新增的目录信息
                            _folderNames.Add(tempfd.FileDictionaryID.ToString(), tempfd.Name);

                            if (NFolderComplete != null)
                            {
                                NFolderComplete(null, new UpdateFolderCompleteEventArgs(tempfd.FileDictionaryID.ToString()));
                            }
                        }
                    }
                }
                else if (submitOperation.HasError)
                {
                    _sdc.RejectChanges();
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        public static void DelFolderToDB(int fileDictionaryID)
        {
            try
            {
                Sys_FileDictionary tempfd = new Sys_FileDictionary();

                if (fileDictionaryID > 0)
                {
                    tempfd.ParentID = fileDictionaryID;
                }

                List<Sys_FileDictionary> q = _sdc.Sys_FileDictionaries.Where(c => c.FileDictionaryID == fileDictionaryID).ToList();
                if (q.Count > 0)
                {
                    int tempint = 0;
                    string tempstr = string.Empty;
                    _tempFileDictionary = new Sys_FileDictionary();
                   
                    tempint = q[0].FileDictionaryID;
                    tempstr = q[0].FileType;
                    _tempFileDictionary.FileDictionaryID = tempint;
                    _tempFileDictionary.FileType = tempstr;

                    _sdc.Sys_FileDictionaries.Remove(q[0]);
                }

                _sdc.SubmitChanges(DelFolderDBCallBack, null);
            }
            catch (Exception ex)
            {
                _sdc.RejectChanges();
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
                        _sdc.RejectChanges();
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        //删除字典中的目录信息 
                        _folderNames.Remove(_tempFileDictionary.FileDictionaryID.ToString());

                        if (DFolderComplete != null)
                        {
                            DFolderComplete(null, new UpdateFolderCompleteEventArgs(_tempFileDictionary.FileDictionaryID.ToString()));
                        }
                    }

                }
                else if (submitOperation.HasError)
                {
                    _sdc.RejectChanges();
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        public static void ModifyFolderToDB(string folderName, int fileDictionaryID)
        {
            try
            {
                Sys_FileDictionary tempfd = new Sys_FileDictionary();

                if (fileDictionaryID > 0)
                {
                    tempfd.ParentID = fileDictionaryID;
                }

                List<Sys_FileDictionary> q = _sdc.Sys_FileDictionaries.Where(c => c.FileDictionaryID == fileDictionaryID).ToList();
                if (q.Count > 0)
                {
                    int tempint = 0;
                    string tempstr = string.Empty;
                    _tempFileDictionary = new Sys_FileDictionary();

                    tempint = q[0].FileDictionaryID;
                    tempstr = q[0].FileType;
                    _tempFileDictionary.FileDictionaryID = tempint;
                    _tempFileDictionary.FileType = tempstr;

                    q[0].Name = folderName;

                    _tempFileDictionary.Name = folderName;
                }

                _sdc.SubmitChanges(ModifyFolderDBCallBack, null);
            }
            catch (Exception ex)
            {
                _sdc.RejectChanges();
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
                        _sdc.RejectChanges();
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        //修改字典中的目录信息 
                        if (_folderNames.ContainsKey(_tempFileDictionary.FileDictionaryID.ToString()))
                        {
                            _folderNames[_tempFileDictionary.FileDictionaryID.ToString()] = _tempFileDictionary.Name;
                        }

                        if (MFolderComplete != null)
                        {
                            MFolderComplete(null, new UpdateFolderCompleteEventArgs(_tempFileDictionary.FileDictionaryID.ToString()));
                        }
                    }
                }
                else if (submitOperation.HasError)
                {
                    _sdc.RejectChanges();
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

            _folderNames.Add("ServiceSystem", "服务体系");

            LoadOperation<Sys_FileDictionary> query = _sdc.Load(_sdc.GetSys_FileDictionaryQuery());

            query.Completed += (sender, e) =>
            {
                try
                {
                    List<Sys_FileDictionary> _fileDictionaryMenu = new List<Sys_FileDictionary>();
                    IList<Sys_FileDictionary> result = new List<Sys_FileDictionary>(((LoadOperation<Sys_FileDictionary>)sender).Entities);

                    foreach (Sys_FileDictionary item in result)
                    {
                        _fileDictionaryMenu.Add(item);
                    }

                    if (_fileDictionaryMenu.Count >= 1)
                    {
                        InitFileDictionaryMenuData(_fileDictionaryMenu, "ServiceSystem");
                    }

                }
                catch (Exception ex)
                {
                    ErrorWindow.CreateNew(ex.Message);
                }
            };
        }

        //获取文件目录ID对应名称
        private static void InitFileDictionaryMenuData(List<Sys_FileDictionary> MenuList,string folderType)
        {
            if (MenuList.Count >= 1)
            {
                foreach (Sys_FileDictionary root in MenuList)
                {
                    _folderNames.Add(root.FileDictionaryID.ToString(), root.Name);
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
