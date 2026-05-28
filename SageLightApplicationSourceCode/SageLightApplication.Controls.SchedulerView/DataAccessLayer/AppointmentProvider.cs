using System;
using System.Net;
using System.Windows;
using System.Xml.Linq;
using System.Linq;
using System.Collections.Generic;
using SageLightApplication.Controls.SchedulerView.Utility;
using SageLightApplication.Controls.SchedulerView.Events;
using SageLightApplication.Controls.SchedulerView.ViewModel;

namespace SageLightApplication.Controls.SchedulerView.DataAccessLayer
{
    public class AppointmentProvider
    {
        #region Variables
        private XDocument xDoc = null;
        private FileIO FileProvider = null;
        #endregion

        #region Event Variables
        public event ApointmentsLoadedHandler Load_Completed;
        public event EventHandler Upload_Completed;
        #endregion

        #region Constructor
        public AppointmentProvider(string AppointmentProfile)
        {
            FileProvider = new FileIO(AppointmentProfile);
            FileProvider.Downloaded += new EventHandler(FileProvider_Downloaded);
            FileProvider.Uploaded += new EventHandler(FileProvider_Uploaded);
        }
        #endregion

        #region Methods
        #region GetAppointments
        public void GetAppointments()
        {
            FileProvider.DownloadFile();
        }
        #endregion

        #region GetAppointmentValueList
        private void GetAppointmentValueList()
        {
            List<AppointmentValueVM> _IList = new List<AppointmentValueVM>();

            foreach (XElement _Item in xDoc.Element("Appointments").Element("Settings").Elements("Add"))
            {
                AppointmentValueVM _AppValue = new AppointmentValueVM();
                _AppValue.ID = Int32.Parse(_Item.Attribute("id").Value);
                _AppValue.Value = (AppointmentValueOptions)Enum.Parse(typeof(AppointmentValueOptions), _Item.Attribute("value").Value, true);
                _AppValue.Color = FunctionExtensions.ConvertStringToColor(_Item.Attribute("color").Value);

                _IList.Add(_AppValue);
            }

            GetAppointmentList(_IList);
        }
        #endregion

        #region GetAppointmentList
        private void GetAppointmentList(List<AppointmentValueVM> _ValueList)
        {
            List<AppointmentVM> _IList = new List<AppointmentVM>();

            foreach (XElement _Item in xDoc.Element("Appointments").Element("Values").Elements("Appointment"))
            {
                if (!String.IsNullOrEmpty(_Item.Attribute("startdate").Value) && !String.IsNullOrEmpty(_Item.Attribute("starttime").Value) && !String.IsNullOrEmpty(_Item.Attribute("enddate").Value) && !String.IsNullOrEmpty(_Item.Attribute("endtime").Value))
                {
                    AppointmentVM _Appointment = new AppointmentVM()
                    {
                        ID = Int32.Parse(_Item.Attribute("id").Value),
                        StartDate = DateTime.Parse(_Item.Attribute("startdate").Value),
                        StartTime = TimeSpan.Parse(_Item.Attribute("starttime").Value),
                        EndDate = DateTime.Parse(_Item.Attribute("enddate").Value),
                        EndTime = TimeSpan.Parse(_Item.Attribute("endtime").Value),
                        Desc = _Item.Attribute("desc").Value
                    };

                    if (_Item.Attribute("value").Value.Length > 0)
                        _Appointment.AppointmentValueViewModel = _ValueList.Where(n => n.ID == Int32.Parse(_Item.Attribute("value").Value)).Single();

                    _IList.Add(_Appointment);
                }
            }

            if (Load_Completed != null)
            {
                Events.ApointmentsLoadedEventArgs e = new ApointmentsLoadedEventArgs(_IList, _ValueList);
                Load_Completed(this, e);
            }
        }
        #endregion

        #region UpdateAppointment
        public List<AppointmentVM> UpdateAppointment(List<AppointmentVM> _List, AppointmentVM app)
        {
            AppointmentVM avm = _List.Where(n => n.ID == app.ID).SingleOrDefault();
            _List.Remove(avm);

            avm.StartDate = app.StartDate;
            avm.StartTime = app.StartTime;
            avm.EndDate = app.EndDate;
            avm.EndTime = app.EndTime;
            avm.IsNewAppointment = app.IsNewAppointment;
            avm.Desc = app.Desc;

            _List.Add(avm);

            SaveXML(_List);
            return _List;
        }
        #endregion

        #region AddNewAppointment
        public List<AppointmentVM> AddNewAppointment(List<AppointmentVM> _List, AppointmentVM app)
        {
            app.ID = _List.Max(n => n.ID) + 1;
            _List.Add(app);
            SaveXML(_List);
            return _List;
        }
        #endregion

        #region SaveXML
        private void SaveXML(List<AppointmentVM> _List)
        {
            if (xDoc != null)
            {
                xDoc.Element("Appointments").Element("Values").RemoveAll();

                foreach (AppointmentVM _App in _List)
                {
                    XElement _NewItem = new XElement("Appointment");

                    XAttribute _NewAtt = new XAttribute("id", _App.ID);
                    _NewItem.Add(_NewAtt);

                    _NewAtt = new XAttribute("startdate", _App.StartDate.ToShortDateString());
                    _NewItem.Add(_NewAtt);

                    _NewAtt = new XAttribute("enddate", _App.EndDate.ToShortDateString());
                    _NewItem.Add(_NewAtt);

                    _NewAtt = new XAttribute("starttime", _App.StartTime.Hours + ":" + _App.StartTime.Minutes);
                    _NewItem.Add(_NewAtt);

                    _NewAtt = new XAttribute("endtime", _App.EndTime.Hours + ":" + _App.EndTime.Minutes);
                    _NewItem.Add(_NewAtt);

                    _NewAtt = new XAttribute("desc", _App.Desc);
                    _NewItem.Add(_NewAtt);

                    _NewAtt = new XAttribute("value", _App.AppointmentValueViewModel.ID.ToString());
                    _NewItem.Add(_NewAtt);

                    xDoc.Element("Appointments").Element("Values").Add(_NewItem);
                }

                FileProvider.StartUpload(System.Text.Encoding.UTF8.GetBytes(xDoc.ToString()));
            }
        }
        #endregion
        #endregion

        #region Events
        #region FileProvider_Downloaded
        private void FileProvider_Downloaded(object sender, EventArgs e)
        {
            xDoc = XDocument.Parse(sender.ToString());
            GetAppointmentValueList();
        }
        #endregion

        #region FileProvider_Uploaded
        private void FileProvider_Uploaded(object sender, EventArgs e)
        {
            if (Upload_Completed != null)
                Upload_Completed(sender, null);
        }
        #endregion
        #endregion
    }
}
