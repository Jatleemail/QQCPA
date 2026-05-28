using System;
using System.Linq;
using SageLightApplication.Web.Models;
using System.Collections.Generic;
using SageLightApplication.Models;
using System.Runtime.InteropServices;
using System.Text;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Views;

namespace SageLightApplication.Helpers
{
    public class USBTokenValidateModule
    {
        private static readonly USBTokenValidateModule _dataSingleton = new USBTokenValidateModule();
        public static USBTokenValidateModule Instance
        {
            get { return _dataSingleton; }
        }

        //验证完成
        public delegate void VerificationCompleted(object sender, USBTokenEventArgs e);
        public event VerificationCompleted Verified;

        private SystemDomainContext _sdc = new SystemDomainContext();
        private int _currentUserID;

        public USBTokenValidateModule()
        {

        }

        public void UserUSBTokenValidate(int userID)
        {
            _currentUserID = userID;
            var query = this._sdc.GetRandomByUserID(userID);
            query.Completed += new EventHandler(Query_Completed);
        }

        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                InvokeOperation<byte[]> result = (InvokeOperation<byte[]>)sender;
                if (result.IsComplete)
                {
                    if (result.HasError)
                    {
                        ErrorWindow.CreateNew(result.Error.InnerException);
                    }
                    else
                    {
                        if (result.Value != null)
                        {
                            //得到随机码，进行计算
                            byte[] tempbytes = (byte[])result.Value;
                            byte[] resultbyte;
                            if (tempbytes.Length == 1)
                            {
                                //用户没有锁定身份锁
                                if (Verified != null)
                                {
                                    Verified(null, new USBTokenEventArgs(true));
                                }
                            }
                            else
                            {
                                USBToken_Result temputr;
                                temputr = USBTokenModule.Instance.GetUSBTokenMD5HMAC(tempbytes);
                                if (temputr.ErrorID != null)
                                {
                                    if (Verified != null)
                                    {
                                        Verified(null, new USBTokenEventArgs(false, temputr.ErrorID));
                                    }
                                }
                                else
                                {
                                    resultbyte = (byte[])temputr.Result;
                                    var query = this._sdc.ValidateUserUSBToken(_currentUserID, resultbyte);
                                    query.Completed += new EventHandler(Validate_Completed);
                                }
                            }
                        }
                        else
                        {
                            if (Verified != null)
                            {
                                Verified(null, new USBTokenEventArgs(false));
                            }
                        }
                    }

                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }


        private void Validate_Completed(object sender, EventArgs e)
        {
            try
            {
                InvokeOperation<bool> result = (InvokeOperation<bool>)sender;
                if (result.IsComplete)
                {
                    if (result.HasError)
                    {
                        ErrorWindow.CreateNew(result.Error.InnerException);
                    }
                    else
                    {
                        if (Verified != null)
                        {
                            if (result.Value)
                            {
                                Verified(null, new USBTokenEventArgs(true));
                            }
                            else
                            {
                                Verified(null, new USBTokenEventArgs(false));
                            }
                        }
                    }

                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

    }

    public class USBTokenEventArgs : EventArgs
    {
        private uint? _errorID;
        public uint? ErrorID
        {
            get { return _errorID; }
            set { _errorID = value; }
        }

        private bool _isVerified;
        public bool IsVerified
        {
            get { return _isVerified; }
            set { _isVerified = value; }
        }

        public USBTokenEventArgs(bool isVerified,uint? errorID=null)
        {
            _isVerified = isVerified;
            _errorID = errorID;
        }
    }
}
