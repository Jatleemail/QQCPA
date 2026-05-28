using System;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using SageLightApplication.Web.Models;
using System.ComponentModel.DataAnnotations;
using SageLightApplication.Helpers;

namespace SageLightApplication.Models
{
    public class PersonnelModel
    {
        private Sys_User _userInf;
        public Sys_User UserInf
        {
            get
            {
                return _userInf;
            }
            set
            {
                _userInf = value;
                if (_userInf != null)
                {
                    Caption = _userInf.Name;
                }
                else
                {
                    Caption = "";
                }
            }
        }

        public string Caption{get; set;}

        public ObservableCollection<PersonnelModel> SubPersonnels { get; set; }

        public PersonnelModel()
        {
        }

        public ObservableCollection<PersonnelModel> InitPersonnelData(List<Sys_User> userList)
        {
            ObservableCollection<PersonnelModel> collection = new ObservableCollection<PersonnelModel>();

            foreach (Sys_User parent in userList)
            {

                PersonnelModel pm=new PersonnelModel();

                pm.UserInf = parent;

                collection.Add(pm);
            }

            if (collection.Count >= 1)
            {
                return collection;
            }
            else
            {
                return null;
            }

        }

    }
}
