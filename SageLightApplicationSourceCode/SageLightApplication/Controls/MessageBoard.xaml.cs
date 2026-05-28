using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using System.Windows.Markup;
using System.Xml;
using System.Text;
using System.Windows.Data;
using SageLightApplication.Assets.Resources;
using System.Windows.Browser;
namespace SageLightApplication.Controls
{
    public partial class MessageBoard : ChildWindow
    {
        //public ObservableCollection<Source> Sources { get; set; }
        /// <summary>
        /// 模块ＩＤ
        /// </summary>
        public int ModuleID { get; set; }
        /// <summary>
        /// 模块下每一项的ＩＤ
        /// </summary>
        public int ModuleItemID { get; set; }
        public string ProjectNumber { get; set; }
        public string ProjectName { get; set; }
        public int Count { get; set; }
        SystemDomainContext systemDomain;
        public MessageBoard()
        {
            InitializeComponent();
            systemDomain = new SystemDomainContext();
            this.Loaded += MessageBoard_Loaded;
        }
        void MessageBoard_Loaded(object sender, RoutedEventArgs e)
        {
            //加载评论条数
            LoadMessCount();
            HandleConditions(false);
        }
        private void LoadMessCount()
        {
            systemDomain.GetMessageBoardCount(ModuleID, ModuleItemID, lo =>
            {
                if (lo.IsComplete)
                {
                    this.Title = ProjectNumber+"  [评论总数：" + lo.Value + "条]";
                }
            }, null);
        }
        //void ReBind()
        //{
        //    systemDomain.Load(systemDomain.GetSys_MessageBoardQuery().Where(w => w.ModuleID == ModuleID && w.ModuleItemID == ModuleItemID), (s) =>
        //    {
        //        LoadOperation<Sys_MessageBoard> loadMessage = s as LoadOperation<Sys_MessageBoard>;
        //        Sources = new ObservableCollection<Source>();
        //        foreach (Sys_MessageBoard item in loadMessage.Entities)
        //        {
        //            Source source = new Source();
        //            source.Content = item.Content;
        //            source.CreateTime = item.CreateTime.Value;
        //            source.Creator = item.Creator;
        //            source.ID = item.ID;
        //            source.ParentID = item.ParentID.Value;
        //            Sources.Add(source);
        //        }
        //        //MessageTreeView.ItemsSource = GetSource();
        //    }
        //     , null);
        //}
        private int PageSize = 5;
        private CustomerDomainContext _cdc = new CustomerDomainContext();

        private PagedCollectionView _pagerSource;

        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set { _pagerSource = value; }
        }
        void LoadData(int pageSize, int pageCurrent)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            this.systemDomain.GetSys_MessageBoardByPager(pageSize, pageCurrent+1, ModuleID, ModuleItemID, lo => {
                if (lo.IsComplete)
                {
                    StackPanel panel = new StackPanel();
                    panel.Orientation = Orientation.Vertical;
                    if (lo.Value.Count > 0)
                    {
                        foreach (spGetSys_MessageBoard_Result result in lo.Value)
                        {
                            if (result != null)
                            {
                                Border border = CreateItemBorder(result);
                                panel.Children.Add(border);
                            }
                        }
                    }
                    else
                    {
                        TextBlock block = new TextBlock();
                        block.FontSize = 12;
                        block.Foreground = new SolidColorBrush(SystemColors.HighlightColor);
                        block.Text = "暂无评论！";
                        panel.Children.Add(block);
                    }
                    MessDataView.Content = panel;
                }
            }, null);
        }
        Border CreateItemBorder(spGetSys_MessageBoard_Result result)
        {
            string borderXaml = "<Border xmlns=\"http://schemas.microsoft.com/client/2007\" BorderBrush=\"{StaticResource ComboBox2PressedBorderBrush}\" BorderThickness=\"1\" Margin=\"2\" Width=\"550\">"
            + "<Grid HorizontalAlignment=\"Stretch\">"
                + "<Grid.ColumnDefinitions>"
                    + "<ColumnDefinition Width=\"100\"/>"
                    + "<ColumnDefinition/>"
                + "</Grid.ColumnDefinitions>"
                + "<Border Height=\"auto\" VerticalAlignment=\"Top\">"
                    + "<Border Margin=\"5\" Height=\"100\" Background=\"{StaticResource WhiteBrush}\">"
                        + "<Grid>"
                            + "<Grid.RowDefinitions>"
                                + "<RowDefinition/>"
                                + "<RowDefinition Height=\"20\"/>"
                            + "</Grid.RowDefinitions>"
                            + "<Image Source=\"/Assets/Resources/Icons/MainPageIcon/man.png\"/>"
                            + "<TextBlock Text=\""+result.Creator+"\" Grid.Row=\"1\" HorizontalAlignment=\"Center\"/>"
                        + "</Grid>"
                    + "</Border>"
                + "</Border>"
                    + "<Border Grid.Column=\"1\" BorderBrush=\"{StaticResource ComboBox2PressedBorderBrush}\" BorderThickness=\"1,0,0,0\">"
                    + "<StackPanel Orientation=\"Vertical\" HorizontalAlignment=\"Stretch\">"
                        + "<Border BorderBrush=\"{StaticResource ComboBox2PressedBorderBrush}\" BorderThickness=\"0,0,0,1\">"
                        + "<Grid>"
                            + "<Grid.ColumnDefinitions>"
                                + "<ColumnDefinition Width=\"*\"/>"
                                + "<ColumnDefinition Width=\"auto\"/>"
                            + "</Grid.ColumnDefinitions>"
                            + "<TextBlock Text=\"发表于："+result.CreateTime+"\" HorizontalAlignment=\"Left\" Margin=\"5,6,0,0\" Height=\"25\">" + "</TextBlock>"
                            + "<HyperlinkButton Name=\"ReplyLink\" Content=\"回复\" Grid.Column=\"1\" HorizontalAlignment=\"Right\" Foreground=\"Blue\" Margin=\"0,-10,10,0\" VerticalAlignment=\"Center\">" + "</HyperlinkButton>"
                        + "</Grid>"
                        + "</Border>";
            if (result.ImpCreUser!=null && result.ImpCreTime!=null)
            {
                borderXaml = borderXaml + "<Border Margin=\"10,5,10,5\" BorderThickness=\"1\" BorderBrush=\"{StaticResource ComboBox2PressedBorderBrush}\">"
                    + "<StackPanel Orientation=\"Vertical\" HorizontalAlignment=\"Stretch\">"
                        + "<TextBlock Text=\"引用 “"+result.ImpCreUser+"”于"+result.ImpCreTime+"发表的评论\" Margin=\"10,5,0,0\"/>"
                        + "<Border Grid.Row=\"1\" BorderBrush=\"{StaticResource ComboBox2PressedBorderBrush}\" BorderThickness=\"0,0,0,1\" Margin=\"5\"/>"
                        + "<RichTextBlock Name=\"ImpContentBlock\" HorizontalAlignment=\"Left\" Width=\"auto\" Height=\"auto\" Margin=\"10,0,0,0\" OverflowContentTarget=\"{Binding ElementName=txtOverflow}\">"
                        + "</RichTextBlock>"
                        + "<RichTextBlockOverflow Name=\"txtOverflow\" HorizontalAlignment=\"Left\" Margin=\"0\" />"
                     + "</StackPanel>"
                + "</Border>";
            }
            borderXaml = borderXaml + "<Border Margin=\"10,2,10,5\" BorderThickness=\"1\">"
                            +"<StackPanel Orientation=\"Vertical\">"
                            + "<Grid>"
                                + "<RichTextBlock Name=\"ContentBlock\" HorizontalAlignment=\"Left\" Width=\"auto\" Height=\"auto\" OverflowContentTarget=\"{Binding ElementName=txtOverflow1}\">"
                                + "</RichTextBlock>"
                                + "<RichTextBlockOverflow Name=\"txtOverflow1\" HorizontalAlignment=\"Left\" Margin=\"0\" />"
                            + "</Grid>";
                            if(!string.IsNullOrEmpty(result.FilePath))
                            {
                                borderXaml = borderXaml +"<Grid Margin=\"20,10,10,5\"  HorizontalAlignment=\"Stretch\">"
                                    + "<Border Padding=\"10,5,10,5\" BorderThickness=\"1\" BorderBrush=\"{StaticResource ComboBox2PressedBorderBrush}\"  HorizontalAlignment=\"Stretch\">"
                                    + "<HyperlinkButton Name=\"FileName\"></HyperlinkButton>"
                                    + "</Border>"
                                + "</Grid>";
                            }
            borderXaml = borderXaml + "</StackPanel>"
                        + "</Border>"
                    + "</StackPanel>"
                + "</Border>"
            + "</Grid>"
            + "</Border>";
            Border temp = (Border)XamlReader.Load(borderXaml);
            // Loaded=\"RichTextBlock_Loaded\"
            RichTextBlock rb = temp.FindName("ImpContentBlock") as RichTextBlock;
            if (rb != null)
            {
                rb.TextWrapping = TextWrapping.Wrap;
                SetRichtextBlock(rb, result.ImpContent);
            }
            RichTextBlock rb1 = temp.FindName("ContentBlock") as RichTextBlock;
            if (rb1 != null)
            {
                rb1.TextWrapping = TextWrapping.Wrap;
                SetRichtextBlock(rb1, result.Content);
            }
            HyperlinkButton hl = temp.FindName("ReplyLink") as HyperlinkButton;
            if (hl != null)
            {
                hl.DataContext = result.ID;
                hl.Click += HyperlinkButton_Click_1;
            }
            HyperlinkButton fileButton = temp.FindName("FileName") as HyperlinkButton;
            if (fileButton != null && !string.IsNullOrEmpty(result.FilePath))
            {
                var xapUri = Application.Current.Host.Source;
                var webUri = new Uri(xapUri, "../");
                fileButton.DataContext = webUri+"Upload"+result.FilePath;
                fileButton.Content = result.FilePath.Substring(result.FilePath.LastIndexOf('/')+1);
                fileButton.Click += fileButton_Click;
            }
            return temp;
        }

        void fileButton_Click(object sender, RoutedEventArgs e)
        {
            HyperlinkButton link = sender as HyperlinkButton;
            if (link != null && link.DataContext != null)
            {
                string Path = link.DataContext.ToString();
                HtmlPage.Window.Eval("window.location.href='" + Path + "'");
                //SageLightApplication.Lib.Helper.FileCollection flc = new Lib.Helper.FileCollection();
                //flc.UIDispatcher = this.Dispatcher;
                //flc.GetDirectoryContents(filePath);
                //flc.DownloadFiles();
            }
        }
        //处理筛选条件
        private void HandleConditions(bool isPagerChanged)
        {
            if (!isPagerChanged)
            {
                List<string> filters = new List<string>();
                filters.Add("ModuleID:" + ModuleID);
                filters.Add("ModuleItemID:" + ModuleItemID);
                DataPagerBindView(filters);
            }
            LoadData(this.PageSize, ListDataPager.PageIndex);
        }

        private void DataPagerBindView(List<string> filters)
        {
            //查询该条件下所有数据量
            systemDomain.GetMessageBoardCount(ModuleID, ModuleItemID, lo =>
            {
                if (lo.IsComplete)
                {
                    int count = lo.Value;
                    ListDataPager.PageSize = this.PageSize;
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < lo.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    ListDataPager.Source = _pagerSource;
                    //输出查询结果的记录总数
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, count);
                }
            }, null);
        }
        //private ObservableCollection<Source> GetSource()
        //{
        //    IEnumerable<Source> rootSource = Sources.Where(w => w.ParentID == 0);
        //    foreach (Source item in rootSource)
        //        GetChildSource(item);
        //    return new ObservableCollection<Source>(rootSource);
        //}
        //private void GetChildSource(Source s)
        //{
        //    foreach (Source item in Sources.Where(w => w.ParentID == s.ID))
        //    {
        //        s.Sources.Add(item);
        //        GetChildSource(item);
        //    }
        //}
        //添加新评论
        private void Button_Click(object sender, RoutedEventArgs e)
        {
            MessageBoardWindow mbw = new MessageBoardWindow();
            mbw.Show();
            mbw.Closed += (s, ee) =>
            {
                MessageBoardWindow mbw2 = s as MessageBoardWindow;
                if (mbw2.DialogResult == true)
                {
                    Sys_MessageBoard ChangeItem = new Sys_MessageBoard();
                    ChangeItem.Content = mbw2.ContentTextBox.Xaml;
                    ChangeItem.CreateTime = DateTime.Now;
                    ChangeItem.Creator = WebContext.Current.User.RealName;
                    ChangeItem.ParentID = 0;
                    ChangeItem.ModuleID = ModuleID;
                    ChangeItem.ModuleItemID = ModuleItemID;
                    if (mbw2.UpFileinfo != null)
                    {
                        ChangeItem.FilePath = "/BBS/" + ModuleItemID + "/" + mbw2.UpFileinfo.Name;
                    }
                    systemDomain.Sys_MessageBoards.Add(ChangeItem);
                    systemDomain.SubmitChanges((ss) =>
                    {
                        if ((ss as SubmitOperation).IsComplete)
                        {
                            LoadMessCount();
                            HandleConditions(false);
                            bool isSms = mbw2.CheckSendSms.IsChecked ?? false ;
                            bool isEmail = mbw2.CheckSendEamil.IsChecked ?? false;
                            string url = "MessageBoard.xaml?ID=" + ModuleID + "&Name=" + ProjectNumber + "&Open=False&ProjectID=" + ModuleItemID + "&ProjectName=" + ProjectName;
                            systemDomain.Sys_SendMessage(ModuleItemID, ProjectName, ProjectName + "(" +  ProjectNumber + ")", WebContext.Current.User.RealName, GetRunText(mbw2.ContentTextBox.Xaml), WebContext.Current.User.UserID, isSms, isEmail, url);
                        }
                    }
                    , null);
                    #region 进行上传
                    if (mbw2.UpFileinfo != null)
                    {
                        SageLightApplication.Lib.Helper.FileCollection flc = new Lib.Helper.FileCollection();
                        flc.UIDispatcher= this.Dispatcher;
                        flc.GetDirectoryContents("/BBS/" + this.ModuleItemID);
                        SageLightApplication.Lib.Helper.UserFile uf = new Lib.Helper.UserFile();
                        SageLightApplication.Lib.Helper.UserFile userFile = new SageLightApplication.Lib.Helper.UserFile();
                        userFile.State = SageLightApplication.Lib.Definitions.Constants.FileStates.PreUpload;
                        userFile.FileName = mbw2.UpFileinfo.Name;
                        userFile.FileExtension = mbw2.UpFileinfo.Extension;
                        userFile.FileStream = mbw2.UpFileinfo.OpenRead();
                        flc.Add(userFile);
                        flc.UploadFiles();
                        //System.IO.FileStream s = new System.IO.FileStream();
                        
                        //System.IO.File.WriteAllBytes(filePath.AbsolutePath,mbw2.UpFileinfo
                    }
                    #endregion
                }
            };
        }
        void aa_Completed(object sender, EventArgs e)
        {
            //throw new NotImplementedException();
        }
        //回复
        private void HyperlinkButton_Click_1(object sender, RoutedEventArgs e)
        {
            MessageBoardWindow mbw = new MessageBoardWindow();
            mbw.Show();
            mbw.Closed += (s, ee) =>
            {
                MessageBoardWindow mbw2 = s as MessageBoardWindow;
                if (mbw2.DialogResult == true)
                {
                    Sys_MessageBoard ChangeItem = new Sys_MessageBoard();
                    ChangeItem.Content = mbw2.ContentTextBox.Xaml;
                    ChangeItem.CreateTime = DateTime.Now;
                    ChangeItem.Creator = WebContext.Current.User.Name;
                    ChangeItem.ParentID = int.Parse((sender as HyperlinkButton).DataContext.ToString());
                    //ChangeItem.ID = ((sender as HyperlinkButton).DataContext as Source).ID;
                    ChangeItem.ModuleID = ModuleID;
                    ChangeItem.ModuleItemID = ModuleItemID;
                    systemDomain.Sys_MessageBoards.Add(ChangeItem);
                    systemDomain.SubmitChanges((ss) =>
                    {
                        if ((ss as SubmitOperation).IsComplete)
                        {
                            LoadMessCount();
                            HandleConditions(false); 
                            bool isSms = mbw2.CheckSendSms.IsChecked ?? false;
                            bool isEmail = mbw2.CheckSendEamil.IsChecked ?? false;
                            string url = "MessageBoard.xaml?ID=" + ModuleID + "&Name=" + ProjectNumber + "&Open=False&ProjectID=" + ModuleItemID + "&ProjectName=" + ProjectName; ;
                            systemDomain.Sys_SendMessage(ModuleItemID,ProjectName, ProjectNumber, WebContext.Current.User.RealName, GetRunText(mbw2.ContentTextBox.Xaml), WebContext.Current.User.UserID, isSms, isEmail, url);
                        }
                    }, null);
                }
            };
        }
        private string GetRunText(string xaml)
        {
            string returnStr = string.Empty;
            Section section = (Section)XamlReader.Load(xaml);
            for (int i = 0; i < section.Blocks.Count; i++)
            {
                Paragraph rcb_paragrph = section.Blocks[i] as Paragraph;
                for (int j = 0; j < rcb_paragrph.Inlines.Count; j++)
                {
                    Inline il = rcb_paragrph.Inlines[j];
                    Paragraph ph = new Paragraph();
                    if (il is Run)
                    {
                        Run newR = (Run)il;
                        returnStr += newR.Text;
                    }
                }
            }
            return returnStr;
        }
        ////修改
        //private void HyperlinkButton_Click_2(object sender, RoutedEventArgs e)
        //{
        //    MessageBoardWindow mbw = new MessageBoardWindow();
        //    mbw.source = (sender as HyperlinkButton).DataContext as Source;
        //    mbw.Show();
        //    mbw.Closed += (s, ee) =>
        //    {
        //        MessageBoardWindow mbw2 = s as MessageBoardWindow;
        //        if (mbw2.DialogResult == true)
        //        {
        //            Sys_MessageBoard ChangeItem = systemDomain.Sys_MessageBoards.Single(w => w.ID == ((sender as HyperlinkButton).DataContext as Source).ID);
        //            ChangeItem.Content = mbw2.ContentTextBox.Xaml;
        //            ChangeItem.CreateTime = DateTime.Now;
        //            ChangeItem.Creator = WebContext.Current.User.Name;
        //            ChangeItem.ParentID = ((sender as HyperlinkButton).DataContext as Source).ParentID;
        //            ChangeItem.ID = ((sender as HyperlinkButton).DataContext as Source).ID;
        //            ChangeItem.ModuleID = ModuleID;
        //            ChangeItem.ModuleItemID = ModuleItemID;
        //            systemDomain.SubmitChanges((ss) =>
        //            {
        //                if ((ss as SubmitOperation).IsComplete)
        //                    HandleConditions(false);
        //            }, null);
        //        }
        //    };
        //}
        //// 删除
        //private void HyperlinkButton_Click_3(object sender, RoutedEventArgs e)
        //{
        //    systemDomain.Sys_MessageBoards.Remove(systemDomain.Sys_MessageBoards.Single(w => w.ID == ((sender as HyperlinkButton).DataContext as Source).ID));
        //    systemDomain.SubmitChanges((ss) =>
        //    {
        //        if ((ss as SubmitOperation).IsComplete)
        //            HandleConditions(false);
        //    }, null);
        //}

        private void RichTextBlock_Loaded(object sender, RoutedEventArgs e)
        {
            if ((sender as RichTextBlock).DataContext != null)
            {
                string str = "";
                string xaml = (sender as RichTextBlock).DataContext.ToString();
                Section section = (Section)XamlReader.Load(xaml);
                for (int i = 0; i < section.Blocks.Count; i++)
                {
                    Paragraph rcb_paragrph = section.Blocks[i] as Paragraph;
                    for (int j = 0; j < rcb_paragrph.Inlines.Count; j++)
                    {
                        Inline il = rcb_paragrph.Inlines[j];
                        if (il is Run)
                        {
                            //获取内容              
                            str += (il as Run).Text;

                            Paragraph ph = new Paragraph();
                            Run run = new Run();
                            run.Text = (il as Run).Text;
                            //获取样式
                            if (il.FontWeight != null)
                            {
                                run.FontWeight = il.FontWeight;
                            }
                            if (il.FontFamily != null)
                            {
                                run.FontFamily = il.FontFamily;
                            }
                            if (Convert.ToString(il.FontSize) != null)
                            {
                                run.FontSize = il.FontSize;
                            }
                            if (il.Foreground != null)
                            {
                                run.Foreground = il.Foreground;
                            }
                            if (il.FontStyle != null)
                            {
                                run.FontStyle = il.FontStyle;
                            }
                            if (il.TextDecorations != null)
                            {
                                run.TextDecorations = il.TextDecorations;
                            }
                            ph.Inlines.Add(run);
                            (sender as RichTextBlock).Blocks.Add(ph);
                        }
                    }
                }
            }
        }

        public void SetRichtextBlock(RichTextBlock block,string xaml)
        { 
            Section section = (Section)XamlReader.Load(xaml);
            for (int i = 0; i < section.Blocks.Count; i++)
            {
                Paragraph rcb_paragrph = section.Blocks[i] as Paragraph;
                for (int j = 0; j < rcb_paragrph.Inlines.Count; j++)
                {
                    Inline il = rcb_paragrph.Inlines[j];
                    Paragraph ph = new Paragraph();
                    if (il is Run)
                    {
                        Run run = GetRun(il);
                        ph.Inlines.Add(run);
                        block.Blocks.Add(ph);
                    }
                    else if (il is Hyperlink)
                    {
                        Hyperlink link = il as Hyperlink;
                        for (int k = 0; k < link.Inlines.Count; k++)
                        {
                            Inline il1 = link.Inlines[k];
                            Hyperlink hl = new Hyperlink();
                            Run run = GetRun(il1);
                            hl.Inlines.Add(run);
                            ph.Inlines.Add(hl);
                            block.Blocks.Add(ph);
                        }
                    }
                }
            }
        }
       
        Run GetRun(Inline il)
        {
            Run run = new Run();
            run.Text = (il as Run).Text;
            //获取样式
            if (il.FontWeight != null)
            {
                run.FontWeight = il.FontWeight;
            }
            if (il.FontFamily != null)
            {
                run.FontFamily = il.FontFamily;
            }
            if (Convert.ToString(il.FontSize) != null)
            {
                run.FontSize = il.FontSize;
            }
            if (il.Foreground != null)
            {
                run.Foreground = il.Foreground;
            }
            if (il.FontStyle != null)
            {
                run.FontStyle = il.FontStyle;
            }
            if (il.TextDecorations != null)
            {
                run.TextDecorations = il.TextDecorations;
            }
            return run;
        }

        private void ListDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            HandleConditions(true);
        }
    }
    //public class Source
    //{
    //    public Source()
    //    {
    //        Sources = new List<Source>();
    //    }
    //    public List<Source> Sources { get; set; }
    //    public int ID { get; set; }
    //    public string Creator { get; set; }
    //    public DateTime CreateTime { get; set; }
    //    public string Content { get; set; }
    //    public int ParentID { get; set; }
    //}
}