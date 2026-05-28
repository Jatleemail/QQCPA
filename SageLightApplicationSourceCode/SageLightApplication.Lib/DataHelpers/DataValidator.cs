using System;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;

namespace SageLightApplication.Lib.Helper
{
    public static class DataValidator
    {
        public static ValidationResult IsGenderValid(string gender, ValidationContext context)
        {
            if (gender.ToLower() == "女" || gender.ToLower() == "男")
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames = new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }

        public static ValidationResult IsNameValid(string gender, ValidationContext context)
        {
            bool result = true;
            string rstr =@",.!?，。！——、？/\";

            if (!string.IsNullOrEmpty(gender))
            {
                for (int i = 0; i < gender.Length; i++)
                {
                    if (rstr.IndexOf(gender.Substring(i, 1)) != -1)
                    {
                        result = false;
                        break;
                    }
                }
            }

            if (result)
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames = new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }

        public static ValidationResult IsEmailValid(string gender, ValidationContext context)
        {
            if (Regex.IsMatch(gender,@"^\w+((-\w+)|(\.\w+))*\@\w+((\.|-)\w+)*\.\w+$") || string.IsNullOrEmpty(gender))
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames = new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }

        public static ValidationResult IsZipCodeValid(string gender, ValidationContext context)
        {
            bool result = true;
            string rstr = "0123456789";

            if (!string.IsNullOrEmpty(gender))
            {
                for (int i = 0; i < gender.Length; i++)
                {
                    if (rstr.IndexOf(gender.Substring(i, 1)) == -1)
                    {
                        result = false;
                        break;
                    }
                }

                if (gender.Length != 6)
                {
                    result = false;
                }
            }

            if (result)
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames = new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }

        public static ValidationResult IsPhoneNumberValid(string gender, ValidationContext context)
        {
            bool result = true;
            string rstr = "+-_()0123456789";

            if (!string.IsNullOrEmpty(gender))
            {
                for (int i = 0; i < gender.Length; i++)
                {
                    if (rstr.IndexOf(gender.Substring(i, 1)) == -1)
                    {
                        result = false;
                        break;
                    }
                }
            }

            if (result)
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames=new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }

        public static ValidationResult IsKeyWordValid(string gender, ValidationContext context)
        {
            if (gender.LastIndexOf("*") == -1 && gender.LastIndexOf("?") == -1)
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames = new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }
        public static ValidationResult AmountValueValid(string Amount, ValidationContext context)
        {
            double Gd=0; 
            double.TryParse(Amount,out Gd);
            if (Gd>=0)
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames = new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }
        public static ValidationResult LetterAndNumberValid(string str, ValidationContext context)
        {
            if (Regex.IsMatch(str, @"^[A-Za-z]+$") || Regex.IsMatch(str, @"^[0-9]+$") || Regex.IsMatch(str, @"^[A-Za-z0-9]+$") || string.IsNullOrEmpty(str))
            {
                return ValidationResult.Success;
            }
            else
            {
                List<string> memberNames = new List<string>();
                memberNames.Add(context.MemberName);
                return new ValidationResult(null, memberNames);
            }
        }
    }
}
