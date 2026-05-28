using System;
using System.Collections.Generic;

namespace SageLightApplication.Lib.Helper
{
    public static class StringLike
    {
        /// <summary>
        /// 用于判断字符串是否匹配
        /// </summary>
        /// <param name="sourceStr">需要判断的字符串</param>
        /// <param name="indexStr">关键字</param>
        /// <returns></returns>
        public static bool Like(string sourceStr, string indexStr)
        {

            bool islike = false;
            int lastw = -1;

            if (indexStr == null || indexStr == "")
            {
                islike = true;
            }
            else
            {
                //对比忽略大小写
                sourceStr = sourceStr.ToLower();
                indexStr = indexStr.ToLower();

                String[] tempfs;
                tempfs = Strfritter(indexStr, "*");

                for (int i = 0; i < tempfs.Length; i++)
                {

                    //如果条件中带?则用自己编写的搜索方法查找否则用indexof
                    if (tempfs[i].IndexOf("?") != -1)
                    {
                        int tempw = -1;
                        string[] tempwhstr = null;
                        string tempsoustr = string.Empty;

                        tempwhstr = Strfritter(tempfs[i], "?");

                        //循环遍历之后的原字符串
                        for (int u = lastw + 1; u < sourceStr.Length - tempfs[i].Length + 1; u++)
                        {
                            tempsoustr = sourceStr.Substring(u, tempfs[i].Length);

                            int whlastw = -1;
                            islike = true;

                            for (int k = 0; k < tempwhstr.Length; k++)
                            {
                                if (tempsoustr.Substring(whlastw + 1, tempwhstr[k].Length) != tempwhstr[k])
                                {
                                    islike = false;
                                    break;
                                }
                                else
                                {
                                    whlastw = whlastw + tempwhstr[k].Length + 1;
                                }
                            }
                            //找到了就退出这次遍历方法
                            if (islike == true)
                            {
                                tempw = u;
                                break;
                            }
                        }
                        //////////////////////////////////////////////////////

                        //找到就临时认为匹配，否则认为不匹配直接退出
                        if (tempw != -1)
                        {
                            islike = true;
                            lastw = tempw - 1 + tempfs[i].Length;
                        }
                        else
                        {
                            islike = false;
                            break;
                        }
                    }
                    else
                    {
                        int tempw = -1;
                        tempw = sourceStr.IndexOf(tempfs[i], lastw + 1);

                        //找到就临时认为匹配，否则认为不匹配直接退出
                        if (tempw != -1)
                        {
                            islike = true;
                            lastw = tempw - 1 + tempfs[i].Length;
                        }
                        else
                        {
                            islike = false;
                            break;
                        }
                    }

                }
            }

            return islike;
        }

        /// <summary>
        /// 将字符串按指定字符分成数组
        /// </summary>
        /// <param name="sourceStr">需要分开的字符串</param>
        /// <param name="fritter">指定字符</param>
        /// <returns></returns>
        private static String[] Strfritter(string sourceStr, string fritter)
        {
            
            List<string> tempzfs = new List<string>();
            int lastw = -1;
            for (int i = 0; i < sourceStr.Length; i++)
            {
                if (sourceStr.Substring(i, 1) == fritter)
                {
                    String tempfs = string.Empty;
                    tempfs = sourceStr.Substring(lastw + 1, i - lastw - 1);
                    tempzfs.Add(tempfs);
                    lastw = i;
                }
            }
            if (sourceStr.Substring(sourceStr.Length - 1, 1) != fritter)
            {
                String tempfs = string.Empty;
                tempfs = sourceStr.Substring(lastw + 1, sourceStr.Length - lastw - 1);
                tempzfs.Add(tempfs);
            }
            return tempzfs.ToArray() as String[];
        }
    }
}
