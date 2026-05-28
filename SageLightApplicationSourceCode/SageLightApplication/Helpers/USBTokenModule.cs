using System;
using System.Linq;
using SageLightApplication.Web.Models;
using System.Collections.Generic;
using SageLightApplication.Models;
using System.Runtime.InteropServices;
using System.Text;

namespace SageLightApplication.Helpers
{
    public class USBTokenModule
    {
        public struct WDirInfo
        {
            public int lID;
            public int lFlags;
            public int lReserved1;
            public int lReserved2;
            public int lReserved3;
            public int lReserved4;
            public int lReserved5;
            public int lReserved6;
            public int lReserved7;
            public int lReserved8;
            public int lReserved9;
            public int lReserved10;
        }

        public struct WFileInfo
        {
            public uint lID;
            public uint lFlags;
            public uint lFileSize;
            public byte ucFileType;
            public byte ucReadAccess;
            public byte ucWriteAccess;
            public byte ucDeleteAccess;
            public byte ucCryptAccess;
            public byte ucReserved1;
            public byte ucReserved12;
            public byte ucReserved13;
            public int ucReserved14;
            public int ucReserved15;
            public byte ucGrantedAccess;
            public byte ucReserved2;
            public byte ucReserved22;
            public byte ucReserved23;
            public int ucReserved24;
            public int ucReserved25;
            public int ucReserved26;
            public int ucReserved27;
        }

        #region 定义api
        private const string _dllName = @"FT_ND_API.dll";
        [DllImport(_dllName)]
        public static extern uint epas_CreateContext(out IntPtr hContextHandle, uint ulFlags, uint ulApiVersion);
        [DllImport(_dllName)]
        public static extern uint epas_OpenDevice(IntPtr hContextHandle, uint ulQueryType, IntPtr pQueryData);
        [DllImport(_dllName)]
        public static extern uint epas_GetProperty(IntPtr hContextHandle, uint ulFlags, IntPtr pRefData, byte[] pPropData, uint ulPropSize);
        [DllImport(_dllName)]
        public static extern uint epas_CreateDir(IntPtr hContextHandle, uint ulFlags, String pucName, String pucGuid, ref WDirInfo pDirInfo, uint ulSizeOfDirInfo);
        [DllImport(_dllName)]
        public static extern uint epas_ChangeDir(IntPtr hContextHandle, uint ulFlags, uint ulDirID, String pucDirName);
        [DllImport(_dllName)]
        public static extern uint epas_GetCurrentDir(IntPtr hContextHandle, uint ulFlags, int[] pulPath, uint ulMaxLevels, out uint pulRetLevels);
        [DllImport(_dllName)]
        public static extern uint epas_DeleteDir(IntPtr hContextHandle, uint ulFlags, uint ulDirID, String pucName);
        [DllImport(_dllName)]
        public static extern uint epas_CreateFile(IntPtr hContextHandle, uint ulFlags, ref WFileInfo pFileInfo, uint ulSizeOfFileInfo);
        [DllImport(_dllName)]
        public static extern uint epas_GetFileInfo(IntPtr hContextHandle, uint ulFlags, uint ulID, String pucName, ref WFileInfo pFileInfo, uint ulFileInfoSize);
        [DllImport(_dllName)]
        public static extern uint epas_OpenFile(IntPtr hContextHandle, uint ulFlags, uint ulFileID, ref WFileInfo pFileInfo, uint ulSizeOfFileInfo);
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
        public static extern uint epas_MD5_HMAC(IntPtr hContextHandle, uint ulFileID1, uint ulFileID2, byte[] pucText, uint ulTextLen,byte[] pucDigest);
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

        /// <summary>
        /// 验证是否存在制定USBToken
        /// </summary>
        /// <param name="hardID">USBToken硬件ID</param>
        /// <returns>USBToken_Result.Result 为bool 表示是否存在</returns>
        public USBToken_Result ValidateUSBToken(string hardID)
        {
            USBToken_Result result = new USBToken_Result();
           
            result = GetUSBTokenHardID();
            if (result.ErrorID != null)
            {
                result.Result = false;
            }
            else
            {
                if (hardID.Equals(result.Result))
                {
                    result.Result = true;
                }
                else
                {
                    result.Result = false;
                }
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
                byte[] pucText =random;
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

        /// <summary>
        /// 将Token写入身份锁
        /// </summary>
        /// <param name="random"></param>
        /// <returns></returns>
        public USBToken_Result PutMD5HMACToUSBToken(string token)
        {
            USBToken_Result result = new USBToken_Result();
            result.Result = false;
            result.ErrorID = null;

            IntPtr g_hToken = IntPtr.Zero;
            uint retval = 0;
            bool isopen = false;

            byte[] outtext1 = new byte[16];
            byte[] outtext2 = new byte[16];
            byte[] pucouttext = new byte[16];

            //查找设备
            retval = epas_CreateContext(out g_hToken, 0, 0x100);
            if (retval == 0)
            {
                isopen = true;
            }
            else
            {
                result.ErrorID = 1;
            }

            //打开
            if (result.ErrorID == null)
            {
                retval = epas_OpenDevice(g_hToken, 0x001, IntPtr.Zero);
                if (0 != retval)
                {
                    result.ErrorID = 3;
                }
            }

            //删除文件
            if (result.ErrorID == null)
            {
                retval = epas_DeleteFile(g_hToken, 0, 1);
                //24为没找到文件
                if (0 != retval && 24 != retval)
                {
                    result.ErrorID = 6;
                }

                if (result.ErrorID == null)
                {
                    retval = epas_DeleteFile(g_hToken, 0, 2);
                    if (0 != retval && 24 != retval)
                    {
                        result.ErrorID = 6;
                    }
                }
            }

            //生成MD5
            if (result.ErrorID == null)
            {
                byte[] tText = Encoding.UTF8.GetBytes(token);
                byte[] pucText = null;
                retval = MD5_HMAC(pucText, 0, tText, (uint)(token.Length), outtext1, outtext2, pucouttext);
                if (0 == retval)
                {
                    result.ErrorID = 7;
                }
            }

            if (result.ErrorID == null)
            {
                WFileInfo fi = new WFileInfo();
                uint tSize;

                //创建文件1
                fi.lID = 1;
                fi.lFlags = 0;
                fi.lFileSize = 16;
                fi.ucFileType = (byte)0x04;       //flag.EPAS_FILETYPE_MD5 0x4;
                fi.ucReadAccess = (byte)0x07;     //flag.EPAS_ACCESS_NONE;
                fi.ucWriteAccess = (byte)0x00;    //flag.EPAS_ACCESS_ANYONE;
                fi.ucCryptAccess = (byte)0x00;    //flag.EPAS_ACCESS_ANYONE;
                retval = epas_CreateFile(g_hToken, 0, ref fi, (uint)Marshal.SizeOf(typeof(WFileInfo)));
                if (0 == retval)
                {
                    fi = new WFileInfo();
                    retval = epas_OpenFile(g_hToken, 0x20, 1, ref fi, (uint)Marshal.SizeOf(typeof(WFileInfo)));//flag.EPAS_FILE_READ 0x10  flag.EPAS_FILE_WRITE 0x20
                    if (0 == retval)
                    {
                        retval = epas_Write(g_hToken, 0, 0, outtext1, 16, out tSize);
                        if (0 == retval)
                        {
                            retval = epas_CloseFile(g_hToken);
                        }
                        else
                        {
                            result.ErrorID = 9;
                        }
                    }
                    else
                    {
                        result.ErrorID = 9;
                    }
                }
                else if (0x0f == retval)
                {
                    result.ErrorID = 8;
                }
                else
                {
                    result.ErrorID = 0;
                }
            }

            if (result.ErrorID == null)
            {
                WFileInfo fi = new WFileInfo();
                uint tSize;

                //创建文件2
                fi.lID = 2;
                fi.lFlags = 0;
                fi.lFileSize = 16;
                fi.ucFileType = (byte)0x04;       //flag.EPAS_FILETYPE_MD5 0x4;
                fi.ucReadAccess = (byte)0x07;     //flag.EPAS_ACCESS_NONE;
                fi.ucWriteAccess = (byte)0x00;    //flag.EPAS_ACCESS_ANYONE;
                fi.ucCryptAccess = (byte)0x00;    //flag.EPAS_ACCESS_ANYONE;
                retval = epas_CreateFile(g_hToken, 0, ref fi, (uint)Marshal.SizeOf(typeof(WFileInfo)));
                if (0 == retval)
                {
                    fi = new WFileInfo();
                    retval = epas_OpenFile(g_hToken, 0x20, 2, ref fi, (uint)Marshal.SizeOf(typeof(WFileInfo)));//flag.EPAS_FILE_READ 0x10  flag.EPAS_FILE_WRITE 0x20
                    if (0 == retval)
                    {
                        retval = epas_Write(g_hToken, 0, 0, outtext2, 16, out tSize);
                        if (0 == retval)
                        {
                            retval = epas_CloseFile(g_hToken);
                        }
                        else
                        {
                            result.ErrorID = 9;
                        }
                    }
                    else
                    {
                        result.ErrorID = 9;
                    }
                }
                else if (0x0f == retval)
                {
                    result.ErrorID = 8;
                }
                else
                {
                    result.ErrorID = 0;
                }
            }

            //关闭设备
            if (isopen)
            {
                epas_CloseDevice(g_hToken);
                epas_DeleteContext(g_hToken);
            }

            if (result.ErrorID == null)
            {
                result.Result = true;
            }

            return result;
        }

        /// <summary>
        /// 根据随机码获得加密过的Token
        /// </summary>
        /// <param name="random"></param>
        /// <returns></returns>
        public USBToken_Result GetUSBTokenMD5HMAC(byte[] random)
        {
            USBToken_Result result = new USBToken_Result();
            result.Result = string.Empty;
            result.ErrorID = null;

            IntPtr g_hToken = IntPtr.Zero;
            uint retval = 0;
            bool isopen = false;

            ulong memory = 0;
            ulong capability = 0;
            byte[] outtext = new byte[16];

            //查找设备
            retval = epas_CreateContext(out g_hToken, 0, 0x100);
            if (retval == 0)
            {
                isopen = true;
            }
            else
            {
                result.ErrorID = 1;
            }

            //打开
            if (result.ErrorID == null)
            {
                retval = epas_OpenDevice(g_hToken, 0x001, IntPtr.Zero);
                if (0 != retval)
                {
                    result.ErrorID = 3;
                }
            }

            //获取信息
            if (result.ErrorID == null)
            {
                byte[] tText = random;
                retval = epas_MD5_HMAC(g_hToken,1, 2, tText, (uint)(random.Length), outtext);
                if (0 != retval)
                {
                    result.ErrorID = 5;
                }
            }

            //关闭设备
            if (isopen)
            {
                epas_CloseDevice(g_hToken);
                epas_DeleteContext(g_hToken);
            }

            if (result.ErrorID == null)
            {
                result.Result = outtext;
            }

            return result;
        }

        /// <summary>
        /// 获取当前第一个USBToken 硬件ID
        /// </summary>
        /// <returns>USBToken_Result.Result 为string 表示hardID</returns>
        public USBToken_Result GetUSBTokenHardID()
        {
            USBToken_Result result = new USBToken_Result();
            result.Result = string.Empty;
            result.ErrorID = null;
            IntPtr g_hToken = IntPtr.Zero;
            uint retval = 0;
            bool isopen = false;

            ulong memory = 0;
            ulong capability = 0;
            uint getid = 0x07;
            uint ulPropSize = 8; //0-4 1-4 b-32 7-8
            StringBuilder friendname = new StringBuilder();
            StringBuilder sernum = new StringBuilder("0x");

            //查找设备
            retval = epas_CreateContext(out g_hToken, 0, 0x100);
            if (retval == 0)
            {
                isopen = true;
            }
            else
            {
                result.ErrorID = 1;
            }

            //打开
            if (result.ErrorID == null)
            {
                retval = epas_OpenDevice(g_hToken, 0x001, IntPtr.Zero);
                if (0 != retval)
                {
                    result.ErrorID = 3;
                }
            }

            //获取信息
            if (result.ErrorID == null)
            {
                byte[] props = new byte[32];
              
                retval = epas_GetProperty(g_hToken, getid, IntPtr.Zero, props, ulPropSize);
                if (0 != retval)
                {
                    result.ErrorID = 4;
                }
                else
                {
                    switch (getid)
                    {
                        case 0x00://EPAS_PROP_MEM_SIZE
                            for (int i = 0; i < 32; i++)
                            {
                                if (props[i] != 0)
                                {
                                    memory += (ulong)(props[i] * Math.Pow(2, i * 8));
                                }
                            }
                            //memory 已计算出大小

                            //清空
                            for (int i = 0; i < 32; i++)
                            {
                                props[i] = 0;
                            }
                            break;
                        case 0x01:
                            for (int i = 0; i < 32; i++)
                            {
                                if (props[i] != 0)
                                {
                                    capability += (ulong)(props[i] * Math.Pow(2, i * 8));
                                }
                            }
                            //capability
                            for (int i = 0; i < 32; i++)
                            {
                                props[i] = 0;
                            }
                            break;
                        case 0x0B://EPAS_PROP_FRIENDLY_NAME
                            for (int i = 0; i < 32; i++)
                            {
                                friendname.Append((char)(props[i]));
                            }

                            for (int i = 0; i < 32; i++)
                            {
                                props[i] = 0;
                            }
                            break;
                        case 0x07://EPAS_PROP_SERNUM
                            for (int i = 8; i > 0; i--)
                            {
                                sernum.Append((Convert.ToString(props[i - 1], 16)).ToUpper());
                            }
                            break;
                    }
                    
                }

            }

            //关闭设备
            if (isopen)
            {
                epas_CloseDevice(g_hToken);
                epas_DeleteContext(g_hToken);
            }

            if (result.ErrorID == null)
            {
                result.Result = sernum.ToString();
            }

            return result;
        }

        /// <summary>
        /// 将UserGUID写入第一个USBToken
        /// </summary>
        /// <param name="userGUID"></param>
        /// <returns></returns>
        private USBToken_Result PutUserGUIDToUSBToken(string userGUID)
        {
            USBToken_Result result = new USBToken_Result();
           

            return result;
        }
    }

    public class USBToken_Result
    {
        public uint? ErrorID { get; set; }
        public object Result { get; set; }
    }

}
