using System;
using System.Collections.Generic;

namespace SageLightApplication.Lib.Helper
{
    public static class NumberInString
    {
        /// <summary>
        /// 用于判断","分隔符字符串内是否包含指定数字
        /// </summary>
        /// <param name="number">数字</param>
        /// <param name="sourceStr">需要判断的字符串</param>
        /// <returns></returns>
        public static bool Include(int number, string sourceStr)
        {
            bool isInclude = false;

            string[] ids = (sourceStr as string).Split(',');
            foreach (string str in ids)
            {
                int id = 0;
                int.TryParse(str, out id);
                if (number == id)
                {
                    isInclude = true;
                    break;
                }
            }

            return isInclude;
        }

    }
}
