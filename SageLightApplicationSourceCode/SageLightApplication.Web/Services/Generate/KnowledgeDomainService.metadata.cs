
namespace SageLightApplication.Web.Models
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.ComponentModel.DataAnnotations;
    using System.Linq;
    using System.ServiceModel.DomainServices.Hosting;
    using System.ServiceModel.DomainServices.Server;


    // MetadataTypeAttribute 将 Doc_ManagementMetadata 标识为类
    //，以携带 Doc_Management 类的其他元数据。
    [MetadataTypeAttribute(typeof(File_Management.File_ManagementMetadata))]
    public partial class File_Management
    {

        // 通过此类可将自定义特性附加到
        //Doc_Management 类的属性。
        //
        // 例如，下面的代码将 Xyz 属性标记为
        //必需属性并指定有效值的格式:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class File_ManagementMetadata
        {

            // 元数据类不会实例化。
            private File_ManagementMetadata()
            {
            }

            public DateTime CreateTime { get; set; }

            public int CreateUserID { get; set; }

            public int FileID { get; set; }

            public Nullable<int> FileSize { get; set; }

            public string FileType { get; set; }

            public string FullPath { get; set; }

            public string Keyword { get; set; }

            public string Name { get; set; }

            public string Path { get; set; }

            public short Profession { get; set; }

            public short ServiceType { get; set; }
        }
    }
}
