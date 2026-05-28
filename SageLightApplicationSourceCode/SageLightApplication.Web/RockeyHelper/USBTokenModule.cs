using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace SageLightApplication.Web.Helper
{
    public class USBTokenModule
    {

        #region 定义api
        private const string _dllName = @"..\..\SharedItems\FT_ND_API.dll";
        [DllImport(_dllName)]
        public static extern uint epas_CreateContext(out IntPtr hContextHandle, uint ulFlags, uint ulApiVersion);
        [DllImport(_dllName)]
        public static extern uint epas_OpenDevice(IntPtr hContextHandle, uint ulQueryType, IntPtr pQueryData);
        [DllImport(_dllName)]
        public static extern uint epas_GetProperty(IntPtr hContextHandle, uint ulFlags, IntPtr pRefData, byte[] pPropData, uint ulPropSize);
        [DllImport(_dllName)]
        public static extern uint epas_ChangeDir(IntPtr hContextHandle, uint ulFlags, uint ulDirID, String pucDirName);
        [DllImport(_dllName)]
        public static extern uint epas_GetCurrentDir(IntPtr hContextHandle, uint ulFlags, int[] pulPath, uint ulMaxLevels, out uint pulRetLevels);
        [DllImport(_dllName)]
        public static extern uint epas_DeleteDir(IntPtr hContextHandle, uint ulFlags, uint ulDirID, String pucName);
        [DllImport(_dllName)]
        public static extern uint epas_Write(IntPtr hContextHandle, uint ulFlags, uint ulOffset, byte[] pucBuffer, uint ulBytesToWrite, out uint pulBytesWritten);
        [DllImport(_dllName)]
        public static extern uint epas_Read(IntPtr hContextHandle, uint ulFlags, uint ulOffset, byte[] pucBuffer, uint ulBytesToRead, out uint pulBytesRead);
        [DllImport(_dllName)]
        public static extern uint epas_CloseFile(IntPtr hContextHandle);
        [DllImport(_dllName)]
        public static extern uint epas_DeleteFile(IntPtr hContextHandle, uint ulFlags, uint ulFileID);
        [DllImport(_dllName)]
        public static extern uint epas_GenRandom(IntPtr hContextHandle, uint ulFlags, byte[] pucBuffer, uint ulBufferSize);
        [DllImport(_dllName)]
        public static extern uint epas_CloseDevice(IntPtr hContextHandle);
        [DllImport(_dllName)]
        public static extern uint epas_DeleteContext(IntPtr hContextHandle);
        [DllImport(_dllName)]
        public static extern uint epas_MD5_HMAC(IntPtr hContextHandle, uint ulFileID1, uint ulFileID2, byte[] pucText, uint ulTextLen, byte[] pucDigest);
        [DllImport(_dllName)]
        public static extern uint MD5_HMAC(byte[] pucText, uint ulText_Len, byte[] pucKey, uint ulKey_Len, byte[] pucKey1, byte[] pucKey2, byte[] pucDigest);

        #endregion

        private static readonly USBTokenModule _dataSingleton = new USBTokenModule();
        public static USBTokenModule Instance
        {
            get { return _dataSingleton; }
        }

        public USBTokenModule()
        {
            _errorName = new Dictionary<uint, string>();

            _errorName.Add(0, "未知错误");
            _errorName.Add(1, "未找到指定的设备");
            _errorName.Add(2, "验证失败");
            _errorName.Add(3, "打开设备失败");
            _errorName.Add(4, "获取信息失败");
            _errorName.Add(5, "身份锁Token获取失败");
            _errorName.Add(6, "删除文件失败");
            _errorName.Add(7, "身份锁Token写入失败");
            _errorName.Add(8, "创建文件失败");
            _errorName.Add(9, "写入文件失败");
        }

        private Dictionary<uint, string> _errorName;
        public string GetErrorName(uint errorID)
        {
            string result = _errorName[0];
            if (_errorName.ContainsKey(errorID))
            {
                result = _errorName[errorID];
            }

            return result;
        }

        public byte[] GetRandom()
        {
            byte[] result = new byte[50];
            System.Random rd = new System.Random(System.DateTime.Now.Millisecond);
            rd.NextBytes(result);

            return result;
        }

        /// <summary>
        /// 根据token和random码计算加密随机码
        /// </summary>
        /// <param name="random"></param>
        /// <param name="token"></param>
        /// <returns></returns>
        public USBToken_Result GetMD5Random(byte[] random, string token)
        {
            USBToken_Result result = new USBToken_Result();
            result.Result = new byte[16];
            result.ErrorID = null;

            uint retval = 0;

            byte[] outtext1 = new byte[16];
            byte[] outtext2 = new byte[16];
            byte[] pucouttext = new byte[16];

            //生成MD5
            if (result.ErrorID == null)
            {
                byte[] tText = Encoding.UTF8.GetBytes(token);
                byte[] pucText = random;
                retval = MD5_HMAC(pucText, (uint)(random.Length), tText, (uint)(token.Length), outtext1, outtext2, pucouttext);
                if (0 == retval)
                {
                    result.ErrorID = 0;
                }
            }

            if (result.ErrorID == null)
            {
                result.Result = pucouttext;
            }

            return result;
        }

    }

    public class USBToken_Result
    {
        public uint? ErrorID { get; set; }
        public object Result { get; set; }
    }

}
