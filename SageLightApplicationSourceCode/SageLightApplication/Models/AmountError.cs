using System;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SageLightApplication.Models
{
    public class AmountError
    {
        private string _error;
        [Display(Name = "错误")]
        public string Error
        {
            get
            {
                return _error;
            }
            set
            {
                _error = value;
                if (!string.IsNullOrEmpty(value))
                {
                    throw new Exception(_error);
                }
            }
        }
    }
}
