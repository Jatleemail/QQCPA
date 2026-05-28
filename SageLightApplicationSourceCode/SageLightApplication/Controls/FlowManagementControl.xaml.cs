using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;

namespace SageLightApplication.Windows
{
    public partial class FlowManagementControl : UserControl
    {
        private FlowDomainContext _flowContext = new FlowDomainContext();
        List<Sys_User> _dealUserList = new List<Sys_User>();
        public List<Sys_User> DealUserList
        {
            get { return _dealUserList; }
            set { _dealUserList = value; }
        }
        List<Sys_User> _readerList = new List<Sys_User>();
        public List<Sys_User> ReaderList
        {
            get { return _readerList; }
            set { _readerList = value; }
        }
        public FlowManagementControl()
        {
            InitializeComponent();
            ContentListBox.Style = ModelListBoxStyle;
        }

        public void SetFlowData(int projectID)
        {

        }

        public void SetUserList(int nodeID, string guid)
        {
            LoadOperation<Flow_DealTransation> load =
                    this._flowContext.Load(this._flowContext.GetReaderAndDealUserQuery(nodeID, guid));

            load.Completed += (s, e) =>
            {

                Flow_DealTransation flow = load.Entities.FirstOrDefault();
                if (flow.Reader != "" && flow.Reader != null)
                {
                    //读取有读取权限的用户
                    string[] readerStr = flow.Reader.Split(',');
                    int[] ids = new int[readerStr.Length];
                    for (int index = 0; index < readerStr.Length; index++ )
                    {
                        int.TryParse(readerStr[index], out ids[index]);
                    }

                    _readerList.Clear();
                    _readerList = CommonDataModel.Instance.AllUser.Where(c => ids.Contains(c.UserID)).ToList();
                    ReaderUserListBox.ItemsSource = _readerList;
                }

                if (flow.DealUser != "" && flow.DealUser != null)
                {
                    string[] dealStr = flow.DealUser.Split(',');
                    int[] ids = new int[dealStr.Length];
                    for (int index = 0; index < dealStr.Length; index++)
                    {
                        int.TryParse(dealStr[index], out ids[index]);
                    }

                    _dealUserList.Clear();
                    _dealUserList = CommonDataModel.Instance.AllUser.Where(c => ids.Contains(c.UserID)).ToList();
                    DealUserListBox.ItemsSource = _dealUserList;
                }
                
            };
            
        }

        #region 事件处理
        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            SetFlowData(1);
            SetUserList(4, "4A97AF8E-A66F-45DC-AABF-5F73F7316B21");
        }

        private void DealUserButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private void ReaderUserButton_Click(object sender, RoutedEventArgs e)
        {

        }
        #endregion

    }
}

