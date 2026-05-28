using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Helpers;
using System.IO;


namespace SageLightApplication.Views.KnowledgeManagement
{
    public partial class FileSearchPage : Page
        {
        
        // 双击操作处理模块
        private DoubleClickHelper fileSearchDoubleClickHelper = new DoubleClickHelper();

        // 文件集合
        private FileCollection _fileCollection;

        // 含有搜索信息的文件集合
        private List<File_Management> _fileCollectionDB=new List<File_Management>();

        //搜索条件集合
        List<SearchConditions> _scs = new List<SearchConditions>();

        //文件路径
        private static string _currentDirectory =  "\\Knowledge\\File";

        //访问数据库的RIA服务
        private SystemDomainContext _sdc = new SystemDomainContext();

        //访问数据库的RIA服务
        private KnowledgeDomainContext _kdc = new KnowledgeDomainContext();

        //文件目录菜单
        public static ObservableCollection<FileDictionaryMenuModel> FileDirectoryMenu = new ObservableCollection<FileDictionaryMenuModel>();

        //存储当前页面ID
        private string moduleID = string.Empty;

        private bool _allowOpen = false;
        #region 注册AllowFileOpen依赖属性，设置是否可以直接打开文件
        public bool AllowFileOpen
        {
            get { return (bool)GetValue(AllowFileOpenProperty); }
            set { SetValue(AllowFileOpenProperty, value); }
        }

        public static readonly DependencyProperty AllowFileOpenProperty = DependencyProperty.Register(
            "AllowFileOpen", typeof(bool), typeof(FileSearchPage), new PropertyMetadata(true, new PropertyChangedCallback(OnAllowFileOpenChanged)));

        private static void OnAllowFileOpenChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            FileSearchPage fb = (sender as FileSearchPage);
            if (fb != null)
            {
                fb._fileCollection.AllowFileOpen = (bool)e.NewValue;
            }
        }
        #endregion

        #region 初始化文件目录
        //初始化文件目录
        private void initFileFolder()
        {
            FileDirectoryMenu.Clear();
            FileDictionaryMenuModel smm = new FileDictionaryMenuModel();

            smm.Name = this.Title;
            smm.RealName = this.Title;
            smm.IconUri = "/Assets/Resources/Icons/MenuIcon/Normal.png";
            smm.FilePath = _currentDirectory;

            smm.Children = new ObservableCollection<FileDictionaryMenuModel>();

            smm.isHaveSun = true;

            FileDirectoryMenu.Add(smm);
            //服务体系文件夹
            FileDictionaryMenuModel smmc = new FileDictionaryMenuModel();

            smmc.Name = FileDictionaryConverter.GetFolderByID("ServiceSystem");
            smmc.RealName = "ServiceSystem";
            smmc.IconUri = "/Assets/Resources/Icons/MenuIcon/Normal.png";
            smmc.FilePath = _currentDirectory;

            smmc.Children = new ObservableCollection<FileDictionaryMenuModel>();

            smmc.isHaveSun = true;
            smm.Children.Add(smmc);
            ////////////////////////////////
            LoadOperation<Sys_FileDictionary> query = _sdc.Load(_sdc.GetSys_FileDictionaryQuery());
            query.Completed += (sender, e) =>
            {
                try
                {
                    ObservableCollection<Sys_FileDictionary> _fileDictionaryMenu = new ObservableCollection<Sys_FileDictionary>();
                    IList<Sys_FileDictionary> result = new List<Sys_FileDictionary>(((LoadOperation<Sys_FileDictionary>)sender).Entities);

                    foreach (Sys_FileDictionary item in result)
                    {
                        _fileDictionaryMenu.Add(item);
                    }

                    if (_fileDictionaryMenu.Count >= 1)
                    {
                        UploadFileManagement.AllFileDictionary = _fileDictionaryMenu;
                        smmc.Children = InitFileDictionaryMenuData(_fileDictionaryMenu, _currentDirectory + "\\ServiceSystem");
                    }

                }
                catch (Exception ex)
                {
                    ErrorWindow.CreateNew(ex.Message);
                }
            };

        }

        //整理树状结构
        private ObservableCollection<FileDictionaryMenuModel> InitFileDictionaryMenuData(ObservableCollection<Sys_FileDictionary> MenuList, string currentPath, FileDictionaryMenuModel parentData = null)
        {
            ObservableCollection<Sys_FileDictionary> parents;

            if (parentData != null)
            {
                parents = new ObservableCollection<Sys_FileDictionary>((from item in MenuList
                                                                        where item.ParentID == parentData.FileDictionaryID
                                                                        orderby item.Sort
                                                                        select item));
            }
            else
            {
                parents = new ObservableCollection<Sys_FileDictionary>((from item in MenuList
                                                                        where item.ParentID == null
                                                                        orderby item.Sort
                                                                        select item));
            }

            //树的根目录
            ObservableCollection<FileDictionaryMenuModel> collection = new ObservableCollection<FileDictionaryMenuModel>();
            if (parents.Count >= 1)
            {
                FileCollection fileCollection = new FileCollection();
                fileCollection.UIDispatcher = this.Dispatcher;

                foreach (Sys_FileDictionary root in parents)
                {
                    FileDictionaryMenuModel smm = new FileDictionaryMenuModel();

                    smm.FileDictionaryID = root.FileDictionaryID;
                    smm.Name = root.Name;
                    smm.RealName = root.FileDictionaryID.ToString();

                    if (root.ParentID == null)
                    {
                        smm.ParentID = 0;
                    }
                    else
                    {
                        smm.ParentID = (Int32)root.ParentID;
                    }
                    smm.IconUri = "/Assets/Resources/Icons/MenuIcon/Normal.png";
                    smm.FilePath = currentPath;

                    if (root.isHaveSun == null)
                    {
                        smm.isHaveSun = false;
                    }
                    else
                    {
                        smm.isHaveSun = (bool)root.isHaveSun;
                    }

                    smm.Children = InitFileDictionaryMenuData(MenuList, currentPath + "\\" + smm.FileDictionaryID, smm);
                    collection.Add(smm);

                }
                
            }
            return collection;
        } 

        #endregion

        public FileSearchPage()
        {
            InitializeComponent();

            //初始化搜索文件列表
            if (_fileCollection == null)
            {
                _fileCollection = new FileCollection();
                _fileCollection.UIDispatcher = this.Dispatcher;
                //FileSearchListBox.ItemsSource = _fileCollection;
                _fileCollection = FileSearchListBox.DisplayFileCollection;
            }

            //获取文件目录ID对应的名称
            FileDictionaryConverter.GetFileDictionaryData();
        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            //return;
            if (!WebContext.Current.User.IsAuthenticated)
            {//未经验证用户身份
                //Todo:将替换成提示页面
                this.NavigationService.Navigate(new Uri("/Views/DefaultPage.xaml", UriKind.Relative));
            }
            else
            {//已验证用户身份
                if (this.NavigationContext.QueryString.ContainsKey("ID"))
                    this.moduleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];

                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    _currentDirectory = this.NavigationContext.QueryString["Path"];

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
            }
        }

        #region 方法

        //返回搜索结果，进行处理
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                myBusyIndicator.IsBusy = false;
                LoadOperation<File_Management> result = (LoadOperation<File_Management>)sender;

                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error);
                }
                else
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        if (result.IsComplete)
                        {
                            List<File_Management> tempFl = new List<File_Management>(result.Entities);

                            foreach (var q in tempFl)
                            {
                                if (q == null)
                                {
 
                                }
                                AddFileToFileCollection(q);
                            }
                        }
                    }
                }

                //根据关键字获取数据完成，添加搜索条件
                AddSearchConditions();
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        /// <summary>
        /// 判断分类是否在分类组里
        /// </summary>
        /// <param name="conditions"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        private int ConditionsContains(List<SearchConditions> conditions, string name)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchConditions tempscs in conditions)
            {
                result++;
                if (tempscs.Title.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }
            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        /// <summary>
        ///判断条件是否在分类里
        /// </summary>
        /// <param name="conditions">条件集合</param>
        /// <param name="valueCaption">查找的条件值</param>
        /// <param name="toValueCaption">查找的条件第2值，若没有填""</param>
        /// <returns></returns>
        private int ConditionContains(List<SearchCondition> conditions, string valueCaption, string toValueCaption)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchCondition tempscs in conditions)
            {
                result++;
                if (tempscs.ValueCaption.Equals(valueCaption, StringComparison.OrdinalIgnoreCase) &&
                    tempscs.ToValueCaption.Equals(toValueCaption, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }

            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        private void AddSearchConditions()
        {
             
            SearchConditions tempscs;
            SearchCondition tempsc;
            try
            {

                _scs.Clear();

                //#region //添加文件分类
                //foreach (File_Management tempDoc in _fileCollectionDB)
                //{
                //    string tempFilePath = string.Empty;
                //    List<string> tempPaths;
                //    string tempStr = string.Empty;
                //    int tempint = 0;
                    
                //    tempFilePath = tempDoc.Path.Substring(_currentDirectory.Length);
                //    tempPaths = tempFilePath.Split('/').ToList();

                //    if (tempPaths[0] == "")
                //    {
                //        tempPaths.RemoveAt(0);
                //    }
                //    tempPaths.Reverse();

                //    if (tempPaths.Count >= 1)
                //    {
                //        if (tempPaths[0] != "")
                //        {
                //            //添加分类和条件
                //            tempStr =tempPaths[tempPaths.Count - 1];
                //            tempint = ConditionsContains(_scs, FileDictionaryConverter.GetFolderByID(tempStr));
                //            if (tempint == -1)
                //            {
                //                tempscs = new SearchConditions();
                //                tempscs.Title = FileDictionaryConverter.GetFolderByID(tempStr);
                //                tempscs.Name = "fileC" + tempStr;
                //                tempscs.CanSelectMultipleItems = true;
                //                _scs.Add(tempscs);
                //                tempint = _scs.Count - 1;

                //                tempsc = new SearchCondition();
                //                tempsc.Value = tempStr;
                //                tempsc.ValueCaption = FileDictionaryConverter.GetFolderByID(tempStr);
                //                tempsc.Priority = 0;
                //                _scs[tempint].Conditions.Add(tempsc);
                //            }

                //            if (tempPaths.Count > 1)
                //            {
                //                int tempCindex = ConditionContains(_scs[tempint].Conditions, FileDictionaryConverter.GetFolderByID(tempPaths[0]), "");

                //                _scs[tempint].Conditions[0].Priority++;
                //                if (tempCindex == -1)
                //                {
                //                    tempsc = new SearchCondition();
                //                    tempsc.Value = tempPaths[0];
                //                    tempsc.ValueCaption = FileDictionaryConverter.GetFolderByID(tempPaths[0]);
                //                    tempsc.Priority = 0;
                //                    _scs[tempint].Conditions.Add(tempsc);
                //                }
                //                else
                //                {
                //                    _scs[tempint].Conditions[tempCindex].Priority++;
                //                }
                //            }
                //        }
                //    }

                //}
                //#endregion

                #region //添加文件类型分类
                tempscs = new SearchConditions();
                tempscs.Title = PageStrings.FileSearchPage_WordFileType;
                tempscs.Name = "style" + Constants.SearchConditionsStyle.FileType.ToString();
                tempscs.CanSelectMultipleItems = true;
                _scs.Add(tempscs);
                foreach (File_Management tempDoc in _fileCollectionDB)
                {
                    string tempStr = string.Empty;
                    int tempint = 0;

                    tempStr = tempDoc.FileType;

                    tempint = _scs.Count - 1;

                    int tempCindex = ConditionContains(_scs[tempint].Conditions, tempStr, "");
                    if (tempCindex == -1)
                    {
                        tempsc = new SearchCondition();
                        tempsc.Value = tempStr;
                        tempsc.Priority = 0;
                        _scs[tempint].Conditions.Add(tempsc);
                    }
                    else
                    {
                        _scs[tempint].Conditions[tempCindex].Priority++;
                    }
                }
                if (_scs[_scs.Count - 1].Conditions.Count <= 1)
                {
                    _scs.RemoveAt(_scs.Count - 1);
                }
                #endregion

                #region //添加发布人分类

                List<int> tempUserIDs = new List<int>();
                tempscs = new SearchConditions();
                tempscs.Title = PageStrings.FileSearchPage_WordCreateUser;
                tempscs.Name = "style" + Constants.SearchConditionsStyle.CreateUser.ToString();
                tempscs.CanSelectMultipleItems = true;
                _scs.Add(tempscs);
                foreach (File_Management tempDoc in _fileCollectionDB)
                {
                    string tempStr = string.Empty;
                    int tempint = 0;
                    Sys_User tempCUser = CommonDataModel.Instance.AllUser.SingleOrDefault(c => c.UserID == tempDoc.CreateUserID);

                    if (tempCUser != null)
                    {
                        tempStr = tempCUser.Name;
                    }
                    else
                    {
                        tempStr = OtherStrings.SearchWord_TempUser;
                    }

                    tempint = _scs.Count - 1;
                    int tempCindex = ConditionContains(_scs[tempint].Conditions, tempStr, "");
                    if (tempCindex == -1)
                    {
                        tempsc = new SearchCondition();
                        tempsc.Value = tempDoc.CreateUserID;
                        tempUserIDs.Add(tempDoc.CreateUserID);
                        tempsc.ValueCaption = tempStr;
                        tempsc.Priority = 0;
                        _scs[tempint].Conditions.Add(tempsc);
                    }
                    else
                    {
                        _scs[tempint].Conditions[tempCindex].Priority++;
                    }
                }
                if (_scs[_scs.Count - 1].Conditions.Count <= 1)
                {
                    _scs.RemoveAt(_scs.Count - 1);
                }
                #endregion

                #region //添加文件大小分类
                tempscs = new SearchConditions();
                tempscs.Title = PageStrings.FileSearchPage_WordFileSize;
                tempscs.Name = "style" + Constants.SearchConditionsStyle.FileSize.ToString();
                tempscs.CanSelectMultipleItems = true;
                _scs.Add(tempscs);
                if (_fileCollectionDB.Count >= 1)
                {

                    int tempint = 0;
                    int minSize = 0;
                    int maxSize = 0;
                    int bint = 0;
                    int eint = 0;
                    int tempdw = 1048576;
                    List<int> allSize = new List<int>();
                    allSize.Add(0);
                    allSize.Add(1);
                    allSize.Add(10);
                    allSize.Add(100);
                    allSize.Add(200);
                    allSize.Add(500);
                    allSize.Add(1000);

                    minSize = (int)_fileCollectionDB.Min(c => c.FileSize);
                    maxSize = (int)_fileCollectionDB.Max(c => c.FileSize);

                    tempint = _scs.Count - 1;

                    tempsc = new SearchCondition();
                    tempsc.Value = minSize / tempdw;
                    tempsc.ValueCaption = (minSize / tempdw).ToString() + " MB";
                    tempsc.ToValue = maxSize / tempdw;
                    tempsc.ToValueCaption = (maxSize / tempdw).ToString() + " MB";
                    tempsc.ValueSuffixes = " MB";
                    tempsc.ToValueSuffixes = " MB";
                    tempsc.AllowsModify = true;
                    tempsc.Priority = 0;
                    if (ConditionContains(_scs[tempint].Conditions, tempsc.ValueCaption, tempsc.ToValueCaption) == -1)
                    {
                        _scs[tempint].Conditions.Add(tempsc);
                    }

                    for (int i = 0; i < allSize.Count - 1; i++)
                    {
                        if ((minSize / tempdw) <= allSize[i])
                        {
                            break;
                        }
                        bint = i;
                    }
                    eint = allSize.Count - 1;
                    for (int i = allSize.Count - 1; i >= 0; i--)
                    {
                        if ((maxSize / tempdw) >= allSize[i])
                        {
                            break;
                        }
                        eint = i;
                    }

                    for (int i = bint; i < eint; i++)
                    {
                        tempsc = new SearchCondition();
                        tempsc.Value = allSize[i];
                        tempsc.ValueCaption = allSize[i].ToString() + " MB";
                        tempsc.ToValue = allSize[i + 1];
                        tempsc.ToValueCaption = allSize[i + 1].ToString() + " MB";
                        tempsc.Priority = 0;
                        if (ConditionContains(_scs[tempint].Conditions, tempsc.ValueCaption, tempsc.ToValueCaption) == -1)
                        {
                            _scs[tempint].Conditions.Add(tempsc);
                        }
                    }

                    if (eint == allSize.Count - 1)
                    {
                        tempsc = new SearchCondition();
                        tempsc.Value = allSize[eint];
                        tempsc.ValueCaption = PageStrings.FileSearchPage_WordGreaterThan + " " + allSize[eint].ToString() + " MB";
                        tempsc.Priority = 0;
                        if (ConditionContains(_scs[tempint].Conditions, tempsc.ValueCaption, tempsc.ToValueCaption) == -1)
                        {
                            _scs[tempint].Conditions.Add(tempsc);
                        }
                    }

                }


                if (_scs[_scs.Count - 1].Conditions.Count == 0)
                {
                    _scs.RemoveAt(_scs.Count - 1);
                }
                #endregion

                #region //添加发布时间分类
                tempscs = new SearchConditions();
                tempscs.Title = PageStrings.FileSearchPage_WordCreateTime;
                tempscs.Name = "style" + Constants.SearchConditionsStyle.CreateTime.ToString();
                tempscs.CanSelectMultipleItems = true;
                _scs.Add(tempscs);
                if (_fileCollectionDB.Count >= 1)
                {

                    int tempint = 0;
                    DateTime minDate = new DateTime();
                    DateTime maxDate = new DateTime();
                    List<DateTime> allDate = new List<DateTime>();
                    minDate = _fileCollectionDB.Min(c => c.CreateTime);
                    maxDate = _fileCollectionDB.Max(c => c.CreateTime);

                    tempint = _scs.Count - 1;

                    tempsc = new SearchCondition();
                    tempsc.Value = minDate;
                    tempsc.ValueCaption = minDate.ToShortDateString();
                    tempsc.ToValue = maxDate;
                    tempsc.ToValueCaption = maxDate.ToShortDateString();
                    tempsc.AllowsModify = true;
                    tempsc.Priority = 0;
                    if (ConditionContains(_scs[tempint].Conditions, tempsc.ValueCaption, tempsc.ToValueCaption) == -1)
                    {
                        _scs[tempint].Conditions.Add(tempsc);
                    }

                    foreach (File_Management tempDoc in _fileCollectionDB)
                    {
                        string tempStr = tempDoc.CreateTime.Year.ToString();
                        DateTime tempDate = new DateTime(tempDoc.CreateTime.Year, 1, 1);

                        tempStr = tempStr + PageStrings.FileSearchPage_WordYear;

                        int tempCindex = ConditionContains(_scs[tempint].Conditions, tempStr, "");

                        if (tempCindex == -1)
                        {
                            tempsc = new SearchCondition();
                            tempsc.Value = tempDate;
                            tempsc.ValueCaption = tempStr;
                            tempsc.Priority = 0;
                            _scs[tempint].Conditions.Add(tempsc);
                        }
                        else
                        {
                            _scs[tempint].Conditions[tempCindex].Priority++;
                        }
                    }

                }

                if (_scs[_scs.Count - 1].Conditions.Count == 0)
                {
                    _scs.RemoveAt(_scs.Count - 1);
                }
                #endregion

                foreach (SearchConditions tscs in _scs)
                {
                    tscs.Priority = tscs.Conditions.Count;
                }

                FileSearchBox.Conditions = _scs;
                FileSearchBox.RefreshAccordion();
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //处理筛选条件
        private void HandleConditions(List<SearchConditions> conditions)
        {
            List<File_Management> result = new List<File_Management>();
            if (conditions != null)
            {
                result.AddRange(_fileCollectionDB);
                #region//筛选文件分类
                //foreach (SearchConditions tempr in conditions)
                //{
                //    List<File_Management> tempResult = new List<File_Management>();
                //    if (tempr.Name.Length >= 5)
                //    {
                //        if (tempr.Name.Substring(0, 5).Equals("fileC"))
                //        {
                //#region//筛选文件分类
                //foreach (SearchConditions tempr in conditions)
                //{
                //    List<File_Management> tempResult = new List<File_Management>();
                //    if (tempr.Name.Length >= 5)
                //    {
                //        if (tempr.Name.Substring(0, 5).Equals("fileC"))
                //        {

                //            IEnumerable<File_Management> tempfr;
                //            tempfr = result.Where(delegate(File_Management c)
                //            {
                //                string tempPath = c.Path.Substring(_currentDirectory.Length) + "/";
                //                bool tresult = false;
                //                if (tempPath.Length >= tempr.Name.Substring(5).Length + 2)
                //                {
                //                    if (tempPath.Substring(0, tempr.Name.Substring(5).Length + 2).Equals("/" + tempr.Name.Substring(5) + "/", StringComparison.OrdinalIgnoreCase))
                //                    {
                //                        foreach (SearchCondition tempsc in tempr.Conditions)
                //                        {
                //                            if (tempPath.IndexOf("/" + (string)tempsc.Value + "/") != -1)
                //                            {
                //                                tresult = true;
                //                                break;
                //                            }
                //                        }
                //                    }
                //                }
                //                return tresult;
                //            }
                //            );

                //            if (tempfr.ToList().Count >= 1)
                //            {
                //                tempResult = tempfr.ToList();
                //            }

                //            result.Clear();
                //            if (tempResult.Count >= 1)
                //            {
                //                result.AddRange(tempResult);
                //                break;
                //            }
                //        }
                //    }
                //}
                #endregion

                #region//发布人筛选

                foreach (SearchConditions tempr in conditions)
                {
                    List<File_Management> tempResult = new List<File_Management>();
                    if (tempr.Name.Equals( "style" + Constants.SearchConditionsStyle.CreateUser.ToString()))
                    {

                        IEnumerable<File_Management> tempfr;
                        tempfr = result.Where(delegate(File_Management c)
                        {
                            int tempUserID = c.CreateUserID;
                            bool tresult = false;
                            foreach (SearchCondition tempsc in tempr.Conditions)
                            {
                                if (tempUserID == (int)tempsc.Value)
                                {
                                    tresult = true;
                                    break;
                                }
                            }
                            return tresult;
                        }
                        );

                        if (tempfr.ToList().Count >= 1)
                        {
                            tempResult = tempfr.ToList();
                        }

                        result.Clear();
                        if (tempResult.Count >= 1)
                        {
                            result.AddRange(tempResult);
                            break;
                        }
                    }

                }

                #endregion

                #region//文件类型筛选

                foreach (SearchConditions tempr in conditions)
                {
                    List<File_Management> tempResult = new List<File_Management>();
                    if (tempr.Name.Equals( "style" + Constants.SearchConditionsStyle.FileType.ToString()))
                    {

                        IEnumerable<File_Management> tempfr;
                        tempfr = result.Where(delegate(File_Management c)
                        {
                            string tempName = c.FileType;
                            bool tresult = false;
                            foreach (SearchCondition tempsc in tempr.Conditions)
                            {
                                if (tempName.Equals((string)tempsc.Value, StringComparison.OrdinalIgnoreCase))
                                {
                                    tresult = true;
                                    break;
                                }
                            }
                            return tresult;
                        }
                        );

                        if (tempfr.ToList().Count >= 1)
                        {
                            tempResult = tempfr.ToList();
                        }

                        result.Clear();
                        if (tempResult.Count >= 1)
                        {
                            result.AddRange(tempResult);
                            break;
                        }
                    }

                }

                #endregion

                #region//文件发布时间筛选

                foreach (SearchConditions tempr in conditions)
                {
                    List<File_Management> tempResult = new List<File_Management>();
                    if (tempr.Name.Equals( "style" + Constants.SearchConditionsStyle.CreateTime.ToString()))
                    {

                        IEnumerable<File_Management> tempfr;
                        tempfr = result.Where(delegate(File_Management c)
                        {
                            DateTime tempDate = c.CreateTime;
                            bool tresult = false;
                            foreach (SearchCondition tempsc in tempr.Conditions)
                            {
                                if (tempsc.Value == null)
                                {
                                    break;
                                }
                                DateTime bDate = (DateTime)tempsc.Value;
                                DateTime eDate = DateTime.Now;
                                if (tempsc.ToValue == null)
                                {
                                    if (tempDate.Year == bDate.Year)
                                    {
                                        tresult = true;
                                        break;
                                    }
                                }
                                else
                                {
                                    eDate = (DateTime)tempsc.ToValue;
                                    if (tempDate >= bDate && tempDate <= eDate.AddDays(1))
                                    {
                                        tresult = true;
                                        break;
                                    }
                                }

                            }
                            return tresult;
                        }
                        );

                        if (tempfr.ToList().Count >= 1)
                        {
                            tempResult = tempfr.ToList();
                        }

                        result.Clear();
                        if (tempResult.Count >= 1)
                        {
                            result.AddRange(tempResult);
                            break;
                        }
                    }

                }

                #endregion

                #region//文件大小筛选

                foreach (SearchConditions tempr in conditions)
                {
                    List<File_Management> tempResult = new List<File_Management>();
                    if (tempr.Name.Equals( "style" + Constants.SearchConditionsStyle.FileSize.ToString()))
                    {

                        IEnumerable<File_Management> tempfr;
                        tempfr = result.Where(delegate(File_Management c)
                        {
                            int tempint = (int)c.FileSize;
                            bool tresult = false;
                            int tempdw = 1048576;
                            foreach (SearchCondition tempsc in tempr.Conditions)
                            {

                                if (tempsc.ToValue == null)
                                {
                                    if (tempint / tempdw >= Convert.ToDouble(tempsc.Value))
                                    {
                                        tresult = true;
                                        break;
                                    }
                                }
                                else
                                {

                                    if (tempint / tempdw >= Convert.ToDouble(tempsc.Value) && tempint / tempdw <= Convert.ToDouble(tempsc.ToValue))
                                    {
                                        tresult = true;
                                        break;
                                    }
                                }

                            }
                            return tresult;
                        }
                        );

                        if (tempfr.ToList().Count >= 1)
                        {
                            tempResult = tempfr.ToList();
                        }

                        result.Clear();
                        if (tempResult.Count >= 1)
                        {
                            result.AddRange(tempResult);
                            break;
                        }
                    }

                }

                #endregion

            }
            else
            {
                result = _fileCollectionDB;
            }

            DisplayConditionsResult(result);
        }

        //对筛选完后的结果重新显示
        private void DisplayConditionsResult(List<File_Management> handleResult)
        {
            _fileCollection.Clear();
            if (_fileCollectionDB.Count > 0)
            {
                List<File_Management> tempFl = handleResult;

                foreach (var q in tempFl)
                {
                    AddFileToFileCollection(q, true);
                }
            }
        }

        /// <summary>
        /// 新增文件到文件集合中
        /// </summary>
        /// <param name="file"></param>
        private void AddFileToFileCollection(File_Management file, bool handle = false)
        {
            bool fileRe = false ;
            //判断文件是否重复
            if (_fileCollection.FileNames.Contains(file.Name))
            {
                var rFileName = _fileCollection.FileList.Where(p => p.FileName ==file.Name);
                foreach (var temprfn in rFileName)
                {
                    if(temprfn.Directory==file.Path)
                    {
                        fileRe=true ;
                        break;
                    }
                }
            }
            try
            {
                if (!fileRe)
                {
                    if (file == null)
                    { 
                    }
                    if (handle == false)
                    {
                        _fileCollectionDB.Add(file);
                    }

                    UserFile userFile = new UserFile();
                    userFile.State = 0;
                    userFile.FileName = file.Name;
                    userFile.FileSize = (double)file.FileSize;
                    userFile.CreateTime = file.CreateTime;
                    if (file.Name == null)
                    { 
                    }
                    userFile.FileExtension = file.Name.Substring(file.Name.LastIndexOf(".") + 1);
                    _fileCollection.Add(userFile);

                    if (file.Path != null)
                    {
                        string[] temppath = file.Path.Split('/');
                        if (temppath.Length > 0)
                        {
                            string tempstr = temppath[temppath.Length - 1];
                            userFile.DisplayDirectory = FileDictionaryConverter.GetFolderByID(tempstr);
                        }
                        _fileCollection[_fileCollection.Count - 1].Directory = file.Path;
                    }
                }
                else
                {//重名
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.FileSearchPage_DataBaseFileReError, file.Name), WindowStrings.PopupWindow_Title, MessageBoxButton.OK);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message);
            }
        }
        private void FileSearchListBox_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            FrameworkElement fe = e.OriginalSource as FrameworkElement;
            fileSearchDoubleClickHelper.SendMessage(fe.ParentOfType<ListBoxItem>());
        }

        //根据路径获取目录ID
        private string GetFolderIDByPath(string path, string rootPath)
        {
            string folderType = string.Empty;
            path = path.Replace("/", "\\");

            if (rootPath.Length + 1 < path.Length)
            {
                folderType = path.Substring(rootPath.Length + 1);

                if (folderType.IndexOf("\\") != -1)
                {
                    folderType = folderType.Substring(0, folderType.IndexOf("\\"));
                }
            }
            else
            {
                folderType = "";
            }
            return folderType;
        }

        /// <summary>
        /// 更新文件夹树状图
        /// </summary>
        public void UpdateFolderTree(ObservableCollection<FileDictionaryMenuModel> directoryMenu = null )
        {
            bool tempbool = false;
            if (directoryMenu == null)
            {
                directoryMenu = FileDirectoryMenu;
                tempbool = true;
            }
            string fileType = string.Empty;
            if (directoryMenu.ToList().Count >= 1)
            {
                fileType = GetFolderIDByPath(directoryMenu[0].FilePath, _currentDirectory);
            }
            foreach (FileDictionaryMenuModel tempdm in directoryMenu)
            {
                if (fileType != "")
                {
                    tempdm.Name = FileDictionaryConverter.GetFolderByID(tempdm.RealName);
                }
                UpdateFolderTree(tempdm.Children);
            }
            if (tempbool)
            {
                FileDictionaryTree.ItemsSource = null;
                FileDictionaryTree.ItemsSource = FileDirectoryMenu;
            }
        }

        //根据文件列表的选定扩展到相应的树状结构
        private void FileDictionaryTreeExpandPath(object sender, EventArgs e)
        {
            FileCollection tempFC = (FileCollection)sender;
            List<FileDictionaryMenuModel> result = treeViewFindPath(UploadFileManagement.CurrentDirectory, FileDirectoryMenu);
            result.Reverse();
            FileDictionaryTree.ExpandPath(result);
        }


        //找到树形目录里对应path值的item
        private List<FileDictionaryMenuModel> treeViewFindPath(string path, ObservableCollection<FileDictionaryMenuModel> parentData)
        {
            List<FileDictionaryMenuModel> tempitem = new List<FileDictionaryMenuModel>();

            foreach (FileDictionaryMenuModel result in parentData)
            {
                //////////////////////////////////////
                string tempstr = string.Empty;
                if (result.RealName.Equals(this.Title) && result.FilePath.Equals(_currentDirectory))
                {
                    tempstr = result.FilePath.Replace("/", "\\");
                }
                else
                {
                    tempstr = result.FilePath.Replace("/", "\\") + "\\" + result.RealName;
                }
                //////////////////////////////////////
                if (tempstr == path)
                {
                    tempitem.Add(result);
                    break;
                }

                if (result.Children.Count >= 1)
                {
                    tempitem = treeViewFindPath(path, result.Children);
                    if (tempitem.Count >= 1)
                    {
                        tempitem.Add(result);
                        break;
                    }
                }
     
            }

            return tempitem; 

        }
        #endregion

        #region 页面事件
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {

            //初始化文件夹树状图
            FileDictionaryTree.ItemsSource = FileDirectoryMenu;

            //初始化文件夹,读取所有目录
            initFileFolder();

            //文件上传路径初始化
            _currentDirectory = _currentDirectory.Replace("/", "\\");
            UploadFileManagement.Directory = _currentDirectory;
            UploadFileManagement.DisplayFileCollection.FolderLoadComplete += new EventHandler<EventArgs>(FileDictionaryTreeExpandPath);
            UploadFileManagement.ModuleID = moduleID + "002";
            UploadFileManagement.AllowFileOpen = _allowOpen;
            UploadFileManagement.ParentFileSearchPage = this;

            //初始化搜索文件列表按钮状态
            FileSearchListBox.ModuleID = moduleID + "001";
            FileSearchListBox.NewFolderButton.Visibility = Visibility.Collapsed;
            FileSearchListBox.UploadFileButton.Visibility = Visibility.Collapsed;
            FileSearchListBox.BackButton.Visibility = Visibility.Collapsed;
            FileSearchListBox.ModifyFileButton.Visibility = Visibility.Collapsed;
            FileSearchListBox.AllowFileOpen = _allowOpen;
            SearchFiles(string.Empty);
            SetFileBoxData();
        }
        /// <summary>
        /// 设置文件管理控件
        /// </summary>
        private void SetFileBoxData()
        {
            Sys_Module sm = GetSystemModule.GetModuleByModuleID(this.moduleID + "003");
            if (sm != null)
            {
                string filePath = sm.FilePath;
                this._allowOpen = (bool)sm.isRemoteOpen;
                myFileBox.SetPermissionAndButton(this.moduleID + "003");
                myFileBox.Directory = Path.Combine(filePath, string.Empty);
                myFileBox.IsSaveToDB = true;
            }
        }
        private void FileInformation_Closed(object sender, EventArgs e)
        {
            FileInformationWindow tempFIW = (FileInformationWindow)sender;
            MessageBox.Show(tempFIW.FileInf[0].CreateTime.ToString());
        }

        private void UploadFileManagement_Loaded(object sender, RoutedEventArgs e)
        {
            
        }

        //当文件夹列表选项改变时更新文件列表位置
        private void FileDictionaryTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            FileDictionaryMenuModel tempFDM = (FileDictionaryMenuModel)e.NewValue;
            string newPath = string.Empty;
            if (tempFDM != null)
            {
                if (tempFDM.RealName.Equals(this.Title) && tempFDM.FilePath.Replace("/","\\").Equals(_currentDirectory))
                {
                    tempFDM.RealName = "";
                }
                newPath = tempFDM.FilePath + "/" + tempFDM.RealName;
                newPath = newPath.Replace("/", "\\");
                UploadFileManagement.CurrentDirectory = newPath;
            }
        }

        private void FileSearchBox_SelectionChanged(object sender, SearchConditionsEventArgs e)
        {
            List<SearchConditions> tempscsr = e.SearchConditions;
            if (_fileCollectionDB.Count >= 1)
            {
                if (tempscsr != null)
                {
                    if (tempscsr.Count >= 1)
                    {
                        HandleConditions(tempscsr);
                    }
                    else
                    {
                        HandleConditions(null);
                    }
                }
                else
                {
                    HandleConditions(null);
                }
            }
        }

        //若管理文件页面删除了文件夹更新目录结构
        private void UploadFileManagement_FileDirectoryChanged(object sender, EventArgs e)
        {
                initFileFolder();
        }

        //若文件列表中有文件删除则删除_fileCollectionDB相应信息
        private void FileSearchListBox_FileDeleteComplete(object sender, SearchListFileDeleteCompletedEventArgs e)
        {
            List<File_Management> tempListdc;
            foreach (File_Management tempdc in e.DeleteFile)
            {
                tempListdc=_fileCollectionDB.Where(c=>c.FileID==tempdc.FileID).ToList();
                if (tempListdc.Count > 0)
                {
                    _fileCollectionDB.Remove(tempListdc[0]);
                }
            }
        }

        //搜索关键字
        private void SearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            SearchFiles(e.Content);
        }
        void SearchFiles(string key)
        {
            if (WebContext.Current.User.IsAuthenticated)
            {
                _fileCollection.Clear();
                _fileCollectionDB.Clear();
                myBusyIndicator.IsBusy = true;
                var query = _kdc.Load(_kdc.GetFileByKeywordQuery(key));
                query.Completed += new EventHandler(Query_Completed);
            }
        }
        #endregion

    }



}