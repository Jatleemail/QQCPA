using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using System.Collections;
using System.Collections.Generic;

namespace SageLightApplication.Controls
{
    public partial class FlowDetailInfoControl : UserControl
    {
        private FlowDomainContext _flowContext = new FlowDomainContext();
        private List<spGetOpinionByTransationGUID_Result> _opinionList = new List<spGetOpinionByTransationGUID_Result>();
        public List<spGetOpinionByTransationGUID_Result> OpinionList
        {
            get { return _opinionList; }
            set { _opinionList = value; }
        }

        private string _projectGUID;
        public string ProjectGUID
        {
            get { return _projectGUID; }
            set { _projectGUID = value; }
        }
        public FlowDetailInfoControl()
        {
            InitializeComponent();
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {

        }

        public void InitializeData(string guid)
        {
            LoadOperation<spGetOpinionByTransationGUID_Result> lo = 
                this._flowContext.Load(this._flowContext.GetOpinionByTransationGUIDQuery(guid));
            lo.Completed += (s, e) =>
            {
                IEnumerator<spGetOpinionByTransationGUID_Result> ie = lo.Entities.GetEnumerator();
                _opinionList.Clear();
                while (ie.MoveNext())
                {
                    if (ie.Current.isCurrentDeal)
                    {
                        FLowNameTextBlock.Text = ie.Current.FlowName;
                        NodeNameTextBlock.Text = ie.Current.NodeName;
                        DealNameTextBlock.Text = ie.Current.ToDoUser;
                    }
                    _opinionList.Add(ie.Current);
                }
                FlowDetailGrid.ItemsSource = _opinionList;
            };
        }

        #region SelectedValue  当前选择的值

        public static readonly DependencyProperty SelectedValueProperty =
          DependencyProperty.Register("SelectedValue", typeof(object), typeof(FlowDetailInfoControl), new PropertyMetadata(new PropertyChangedCallback(SelectedValuePathPropertyChangedCallBack)));
        /// <summary>  
        /// 当前选择的值  
        /// </summary>  
        public object SelectedValue
        {
            get
            {
                return this.GetValue(SelectedValueProperty);
            }
            set
            {
                this.SetValue(SelectedValueProperty, value);
            }
        }

        /// <summary>
        /// 设置默认值的回调事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="args"></param>
        public static void SelectedValuePathPropertyChangedCallBack(DependencyObject sender, DependencyPropertyChangedEventArgs args)
        {
            if (sender != null)
            {
                FlowDetailInfoControl flow = sender as FlowDetailInfoControl;
                flow.InitializeData(args.NewValue.ToString());
            }
        }
        #endregion
    }
}
