using System.Collections.Generic;
using System;
namespace SageLightApplication.Lib.Definitions
{
    /// <summary>
    /// 目录内容
    /// </summary>
    public class DirectoryContent
    {
        private Constants.DirectoryType _type;
        private string _directory;
        private string _name;
        private long _length = 0;
        private string _extension = string.Empty;
        private DateTime _createTime;

        /// <summary>
        /// 创建时间
        /// </summary>
        public DateTime CreateTime
        {
            get { return _createTime; }
            set { _createTime = value; }
        }

        /// <summary>
        /// 内容类型
        /// </summary>
        public Constants.DirectoryType Type
        {
            get { return _type; }
            set { _type = value; }
        }

        /// <summary>
        /// 当前所在目录
        /// </summary>
        public string Directory
        {
            get { return _directory; }
            set { _directory = value; }
        }

        /// <summary>
        /// 内容名称
        /// </summary>
        public string Name 
        {
            get { return _name; }
            set { _name = value; }
        }

        /// <summary>
        /// 内容长度
        /// </summary>
        public long Length
        {
            get { return _length; }
            set { _length = value; }
        }

        /// <summary>
        /// 内容扩展名
        /// </summary>
        public string Extension
        {
            get { return _extension; }
            set { _extension = value; }
        }
    }

    /// <summary>
    /// 目录内容列表
    /// </summary>
    public class DirectoryContents
    {
        private List<DirectoryContent> _directoryList;

        public List<DirectoryContent> DirectoryList
        {
            get 
            {
                if (_directoryList == null)
                    _directoryList = new List<DirectoryContent>();

                return _directoryList;
            }
            set { _directoryList = value; }
        }
    }
}
