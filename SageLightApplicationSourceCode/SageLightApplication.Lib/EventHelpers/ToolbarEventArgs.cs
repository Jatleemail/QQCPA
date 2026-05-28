using System;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Lib.Helper
{ 
    public class ToolbarEventArgs: EventArgs
    {
        /// <summary>
        /// 工具栏单击事件类型
        /// </summary>
        private Constants.ToolbarAction _toolbarAction;
        public Constants.ToolbarAction ToolbarAction
        {
            get { return _toolbarAction; }
            set { _toolbarAction = value; }
        }

        /// <summary>
        /// 工具栏单击事件内容
        /// </summary>
        private string _content;
        public string Content
        {
            get { return _content; }
            set { _content = value; }
        }

        public ToolbarEventArgs(Constants.ToolbarAction ToolbarAction, string content)
        {
            _toolbarAction = ToolbarAction;
            _content = content;
        }
    }
}
