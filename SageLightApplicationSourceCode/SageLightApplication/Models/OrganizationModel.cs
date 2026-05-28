using System;
using System.Linq;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using System.ComponentModel.DataAnnotations;

namespace SageLightApplication.Models
{
    /// <summary>
    /// 组织结构树形菜单模型
    /// </summary>
    public class OrganizationModel : ComplexObject
    {        
        public string OrganizationID { get; set; }
        
        [Display(Name="名称")]
        [Required(ErrorMessage="不能为空")]
        public string Name { get; set; }
        public string ShortName { get; set; }
        [Display(Name="机构名称")]        
        public byte InstitutionID { get; set; }
        public string Type { get; set; }
        [Display(Name = "负责人")]
        [Required(ErrorMessage = "负责人不能为空")]
        public string Leader { get; set; }

        [Display(Name = "创建日期")]
        [DataTypeAttribute(DataType.Date, ErrorMessage = "日期输入错误")]
        public DateTime CreateOrganizationTime { get; set; }
        public string ConnetPerson { get; set; }
        public string Phone { get; set; }
        public string Fax { get; set; }
        public string ZipCode { get; set; }
        public string Address { get; set; }
        public string Description { get; set; }
        public Int16 Sort { get; set; }
        public ObservableCollection<OrganizationModel> SubOrganizations { get; set; }

        public OrganizationModel()
        {
            InstitutionID = 0;
            CreateOrganizationTime = DateTime.Today;
            Sort = 1;
        }

        public ObservableCollection<OrganizationModel> InitOrganizationData(List<Sys_Organization> OrganizationList)
        {
            List<Sys_Organization> roots = (from item in OrganizationList
                                      where item.ParentOrganizationID == null
                                      orderby item.Sort
                                      select item).ToList<Sys_Organization>();
            if (roots.Count >= 1)
            {//树的根目录
                ObservableCollection<OrganizationModel> collection = new ObservableCollection<OrganizationModel>();
                foreach (Sys_Organization root in roots)
                {                    
                    OrganizationModel om = new OrganizationModel();
                    om.OrganizationID = root.OrganizationID;
                    om.Name = root.Name;
                    om.ShortName = root.ShortName;
                    om.InstitutionID = (byte)(root.InstitutionID == null ? 0 : root.InstitutionID);
                    om.Type = root.Type;
                    om.Leader = root.Leader;
                    om.CreateOrganizationTime = (DateTime)(root.CreateOrganizationTime == null? DateTime.Today:root.CreateOrganizationTime);
                    om.ConnetPerson = root.ConnetPerson;
                    om.Phone = root.Phone;
                    om.Fax = root.Fax;
                    om.ZipCode = root.ZipCode;
                    om.Address = root.Address;
                    om.Description = root.Description;
                    om.Sort = (Int16)(root.Sort == null ? 0 : root.Sort);
                    om.SubOrganizations = SubOrganization(om, OrganizationList);
                    collection.Add(om);
                }
                return collection;
            }
            else
                return null;
        }

        private ObservableCollection<OrganizationModel> SubOrganization(OrganizationModel parentData, IList<Sys_Organization> organizationList)
        {
            //添加子节点数据
            List<Sys_Organization> childs = (from item in organizationList
                                       where item.ParentOrganizationID == parentData.OrganizationID
                                       orderby item.Sort
                                       select item).ToList<Sys_Organization>();
            if (childs.Count >= 1)
            {
                ObservableCollection<OrganizationModel> collection = new ObservableCollection<OrganizationModel>();
                foreach (Sys_Organization child in childs)
                {
                    OrganizationModel om = new OrganizationModel();
                    om.OrganizationID = child.OrganizationID;
                    om.Name = child.Name;
                    om.ShortName = child.ShortName;
                    om.InstitutionID = (byte)(child.InstitutionID == null ? 0 : child.InstitutionID);
                    om.Type = child.Type;
                    om.Leader = child.Leader;
                    om.CreateOrganizationTime = (DateTime)(child.CreateOrganizationTime == null ? DateTime.Today : child.CreateOrganizationTime);
                    om.ConnetPerson = child.ConnetPerson;
                    om.Phone = child.Phone;
                    om.Fax = child.Fax;
                    om.ZipCode = child.ZipCode;
                    om.Address = child.Address;
                    om.Description = child.Description;
                    om.Sort = (Int16)(child.Sort == null ? 0 : child.Sort);
                    om.SubOrganizations = SubOrganization(om, organizationList);
                    collection.Add(om);
                }
                return collection;
            }
            else
                return null;
        }
    }
}
