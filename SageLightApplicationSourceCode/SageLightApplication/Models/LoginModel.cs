
using System.ComponentModel.DataAnnotations;
using System.ServiceModel.DomainServices.Client;
using System.ServiceModel.DomainServices.Client.ApplicationServices;
using System;
namespace SageLightApplication.Models
{
    public class LoginModel : ComplexObject
    {
        private string _loginName;
        //private bool rememberMe;
        private LoginOperation _currentLoginOperation;

        /// <summary>
        /// 获取和设置用户名。
        /// </summary>
        [Display(Name = "用户名")]
        [Required(ErrorMessage="不能为空")]
        public string LoginName
        {
            get
            {
                return this._loginName;
            }

            set
            {
                if (this._loginName != value)
                {
                    this.ValidateProperty("LoginName", value);
                    this._loginName = value;
                    this.RaisePropertyChanged("LoginName");
                }
            }
        }

        /// <summary>
        /// 获取或设置返回密码的函数。
        /// </summary>
        internal Func<string> PasswordAccessor { get; set; }

        /// <summary>
        /// 获取和设置密码。
        /// </summary>
        [Display(Name="")]
        [Required(ErrorMessage = "密码不能为空")]
        public string Password
        {
            get
            {
                return (this.PasswordAccessor == null) ? string.Empty : this.PasswordAccessor();
            }
            set
            {
                this.ValidateProperty("Password", value);

                // 请不要将密码存储在私有字段中，因为不应以纯文本形式在内存中存储密码。
                // 而应将提供的 PasswordAccessor 用作该值的后备存储。

                this.RaisePropertyChanged("Password");
            }
        }

        /// <summary>
        /// 获取和设置一个值，该值指示是否应记录用户的身份验证信息以用于将来的登录。
        /// </summary>
        //[Display(Name = "保持登录状态")]
        //public bool RememberMe
        //{
        //    get
        //    {
        //        return this.rememberMe;
        //    }

        //    set
        //    {
        //        if (this.rememberMe != value)
        //        {
        //            this.ValidateProperty("RememberMe", value);
        //            this.rememberMe = value;
        //            this.RaisePropertyChanged("RememberMe");
        //        }
        //    }
        //}

        /// <summary>
        /// 获取或设置当前登录操作。
        /// </summary>
        internal LoginOperation CurrentLoginOperation
        {
            get
            {
                return this._currentLoginOperation;
            }
            set
            {
                if (this._currentLoginOperation != value)
                {
                    if (this._currentLoginOperation != null)
                    {
                        this._currentLoginOperation.Completed -= (s, e) => this.CurrentLoginOperationChanged();
                    }

                    this._currentLoginOperation = value;

                    if (this._currentLoginOperation != null)
                    {
                        this._currentLoginOperation.Completed += (s, e) => this.CurrentLoginOperationChanged();
                    }

                    this.CurrentLoginOperationChanged();
                }
            }
        }

        /// <summary>
        /// 获取一个值，该值指示用户当前是否正在登录。
        /// </summary>
        [Display(AutoGenerateField = false)]
        public bool IsLoggingIn
        {
            get
            {
                return this.CurrentLoginOperation != null && !this.CurrentLoginOperation.IsComplete;
            }
        }

        /// <summary>
        /// 获取一个值，该值指示用户当前是否可以登录。
        /// </summary>
        [Display(AutoGenerateField = false)]
        public bool CanLogIn
        {
            get
            {
                return !this.IsLoggingIn;
            }
        }

        /// <summary>
        /// 在当前登录操作更改时引发与操作相关的属性更改通知。
        /// </summary>
        private void CurrentLoginOperationChanged()
        {
            this.RaisePropertyChanged("IsLoggingIn");
            this.RaisePropertyChanged("CanLogIn");
        }

        /// <summary>
        /// 使用此实体中存储的数据创建新 <see cref="LoginParameters"/> 实例。
        /// </summary>
        public LoginParameters ToLoginParameters()
        {
            return new LoginParameters(this.LoginName, this.Password, false, null);
        }
    }
}
