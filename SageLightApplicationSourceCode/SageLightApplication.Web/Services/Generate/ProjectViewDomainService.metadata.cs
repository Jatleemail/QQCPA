
namespace SageLightApplication.Web.Models
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.ComponentModel.DataAnnotations;
    using System.Linq;
    using System.ServiceModel.DomainServices.Hosting;
    using System.ServiceModel.DomainServices.Server;


    // The MetadataTypeAttribute identifies viewProjectInfoMetadata as the class
    // that carries additional metadata for the viewProjectInfo class.
    [MetadataTypeAttribute(typeof(viewProjectInfo.viewProjectInfoMetadata))]
    public partial class viewProjectInfo
    {

        // This class allows you to attach custom attributes to properties
        // of the viewProjectInfo class.
        //
        // For example, the following marks the Xyz property as a
        // required property and specifies the format for valid values:
        //    [Required]
        //    [RegularExpression("[A-Z][A-Za-z0-9]*")]
        //    [StringLength(32)]
        //    public string Xyz { get; set; }
        internal sealed class viewProjectInfoMetadata
        {

            // Metadata classes are not meant to be instantiated.
            private viewProjectInfoMetadata()
            {
            }

            public string Name { get; set; }

            public int ProjectID { get; set; }

            public string ProjectName { get; set; } 
        }
    }
}
