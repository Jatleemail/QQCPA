using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.Serialization;
using System.ComponentModel.DataAnnotations;
using SageLightApplication.Lib.Helper;

namespace SageLightApplication.Models
{
    //文件夹树状列表类型
    public class FileDictionaryMenuModel
    {
        public int FileDictionaryID { get; set; }
        public string Name { get; set; }
        public string RealName { get; set; }
        public Int32 ParentID { get; set; }
        public string IconUri { get; set; }
        public string FilePath { get; set; }
        public bool isHaveSun { get; set; }
        public int Sort { get; set; }
        public ObservableCollection<FileDictionaryMenuModel> Children { get; set; }
    }

    //定义上传文件信息类型
    public class FileInformation
    {
        [Display(Name = "文件的关键字", Description = "不能含有*?通配符")]
        [CustomValidation(typeof(DataValidator), "IsKeyWordValid",ErrorMessage="不能含有*?通配符")]
        public string Keyword { get; set; }
        public string CreatePerson { get; set; }
        public int CreatePersonID { get; set; }
        [Display(Name = "修改日期")]
        public DateTime CreateTime { get; set; }
        public string FileName { get; set; }
        public string FilePath { get; set; }
        public bool Cover { get; set; }
        public int FileID { get; set; }

        public FileInformation()
        {
            this.Cover = false;
            this.FileID = 0;
        }
    }

    //扩展FileInformation的深复制方法
    public static class ExtensionFileInformationMethods
    {
        public static FileInformation DeepCopy(this FileInformation oSource)
        {
            FileInformation oClone;

            DataContractSerializer dcs = new DataContractSerializer(typeof(FileInformation));

            using (MemoryStream ms = new MemoryStream())
            {
                dcs.WriteObject(ms, oSource);
                ms.Position = 0;
                oClone = (FileInformation)dcs.ReadObject(ms);
            }

            return oClone;
        }
    }
}
