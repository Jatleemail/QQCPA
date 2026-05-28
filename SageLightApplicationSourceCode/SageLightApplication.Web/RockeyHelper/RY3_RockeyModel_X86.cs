using System;
using System.Collections.Generic;
using System.Text;
using System.Runtime.InteropServices;
using System.IO;


namespace SageLightApplication.Web.Helper
{
    #region 定义加密锁所需类型
    public class RY3_DEFINE
    {
        
        public const uint RY_SUCCESS = 0x00000000;              // 操作成功
        public const uint RY_NOT_FOUND = 0xF0000001;            // 未找到指定的设备
        public const uint RY_INVALID_PARAMETER = 0xF0000002;	// 参数错误
        public const uint RY_COMM_ERROR = 0xF0000003;			// 通讯错误
        public const uint RY_INSUFFICIENT_BUFFER = 0xF0000004;	// 缓冲区空间不足
        public const uint RY_NO_LIST = 0xF0000005;			    // 没有找到设备列表
        public const uint RY_DEVPIN_NOT_CHECK = 0xF0000006;		// 开发商口令没有验证
        public const uint RY_USERPIN_NOT_CHECK = 0xF0000007;	// 用户口令没有验证
        public const uint RY_RSA_FILE_FORMAT_ERROR = 0xF0000008;// RSA文件格式错误
        public const uint RY_DIR_NOT_FOUND = 0xF0000009;		// 目录没有找到
        public const uint RY_ACCESS_DENIED = 0xF000000A;		// 访问被拒绝
        public const uint RY_ALREADY_INITIALIZED = 0xF000000B;	// 产品已经初始化
        public const uint RY_INCORRECT_PIN = 0xF0000C00;		// 密码不正确
        public const uint RY_DF_SIZE = 0xF000000D;		        // 指定的目录空间大小不够
        public const uint RY_FILE_EXIST = 0xF000000E;		    // 文件已存在
        public const uint RY_UNSUPPORTED = 0xF000000F;			// 功能不支持或尚未建立文件系统
        public const uint RY_FILE_NOT_FOUND = 0xF0000010;		// 未找到指定的文件
        public const uint RY_ALREADY_OPENED = 0xF0000011;		// 卡已经被打开
        public const uint RY_DIRECTORY_EXIST = 0xF0000012;		// 目录已存在
        public const uint RY_CODE_RANGE = 0xF0000013;			// 虚拟机内存地址溢出
        public const uint RY_INVALID_POINTER = 0xF0000014;		// 虚拟机错误的指针
        public const uint RY_GENERAL_FILESYSTEM = 0xF0000015;	// 常规文件系统错误 
        public const uint RY_OFFSET_BEYOND = 0xF0000016;		// 文件偏移量超出文件大小
        public const uint RY_FILE_TYPE_MISMATCH = 0xF0000017;   // 文件类型不匹配
        public const uint RY_PIN_BLOCKED = 0xF0000018;		    // PIN码锁死
        public const uint RY_INVALID_HANDLE = 0xF0000019;		// 无效的句柄
        public const uint RY_ERROR_UNKNOWN = 0xFFFFFFFF;		// 未知的错误


        public const uint RY_C51_SUCCESS = 0x00000000;			//	成功
        public const uint RY_C51_UNKNOWN = 0x00000001;			//	未知错误
        public const uint RY_C51_INVALID_PARAMETER = 0x00000002;//	无效的参数
        public const uint RY_C51_INVALID_ADDRESS = 0x00000003;	//	无效的地址,虚拟机地址越界
        public const uint RY_C51_INVALID_SIZE = 0x00000004;		//	无效的长度
        public const uint RY_C51_FILE_NOT_FOUND = 0x00000005;	//	文件没找到
        public const uint RY_C51_ACCESS_DENIED = 0x00000006;	//	访问文件失败
        public const uint RY_C51_FILE_SELECT = 0x00000007;		//	文件打开个数已达上限
        public const uint RY_C51_INVALID_HANDLE = 0x00000008;	//	无效的文件句柄
        public const uint RY_C51_FILE_OUT_OF_RANGE = 0x00000009;//	文件读写越界
        public const uint RY_C51_FILE_TYPE_MISMATCH = 0x0000000A;//	文件存在但类型不匹配
        public const uint RY_C51_FILE_SIZE_MISMATCH = 0x0000000B;//	文件存在但长度不匹配
        public const uint RY_C51_NO_SPACE = 0x0000000C;			 //	文件夹空间不足
        public const uint RY_C51_FILE_EXIST = 0x0000000D;		 //	文件或子目录已存在
        public const uint RY_C51_INVALID_KEY_FORMAT = 0x0000000E;//	无效的RSA密钥文件格式
        public const uint RY_C51_KEY_LEN_MISMATCH = 0x0000000F;	 //  用户传入的密钥长度与实际长度不匹配
        public const uint RY_C51_RSA_INVALID_KEY_FILE = 0x00000010;	//	文件类型不符合要求
        public const uint RY_C51_RSA_ENC_DEC_FAILED = 0x00000011;	//	RSA加密解密失败

        private static readonly RY3_DEFINE _dicSingleton = new RY3_DEFINE();
        public static RY3_DEFINE Instance
        {
            get { return _dicSingleton; }
        }

        private Dictionary<uint, string> _errorName;
        public string GetErrorName(uint errorID)
        {
            string result = _errorName[RY3_DEFINE.RY_ERROR_UNKNOWN];
            if (_errorName.ContainsKey(errorID))
            {
                result = _errorName[errorID];
            }

            return result;
        }

        private Dictionary<uint, string> _c51ErrorName;
        public string GetC51ErrorName(uint errorID)
        {
            string result = _c51ErrorName[RY3_DEFINE.RY_ERROR_UNKNOWN];
            if (_c51ErrorName.ContainsKey(errorID))
            {
                result = _c51ErrorName[errorID];
            }
            
            return result;
        }

        public RY3_DEFINE()
        {
            _errorName = new Dictionary<uint, string>();

            _errorName.Add(RY3_DEFINE.RY_SUCCESS, "操作成功");
            _errorName.Add(RY3_DEFINE.RY_NOT_FOUND, "未找到指定的设备");
            _errorName.Add(RY3_DEFINE.RY_INVALID_PARAMETER, "参数错误");
            _errorName.Add(RY3_DEFINE.RY_COMM_ERROR, "通讯错误");
            _errorName.Add(RY3_DEFINE.RY_INSUFFICIENT_BUFFER, "缓冲区空间不足");
            _errorName.Add(RY3_DEFINE.RY_NO_LIST, "没有找到设备列表");
            _errorName.Add(RY3_DEFINE.RY_DEVPIN_NOT_CHECK, "开发商口令没有验证");
            _errorName.Add(RY3_DEFINE.RY_USERPIN_NOT_CHECK, "用户口令没有验证");
            _errorName.Add(RY3_DEFINE.RY_RSA_FILE_FORMAT_ERROR, "RSA文件格式错误");
            _errorName.Add(RY3_DEFINE.RY_DIR_NOT_FOUND, "目录没有找到");
            _errorName.Add(RY3_DEFINE.RY_ACCESS_DENIED, "访问被拒绝");
            _errorName.Add(RY3_DEFINE.RY_ALREADY_INITIALIZED, "产品已经初始化");
            _errorName.Add(RY3_DEFINE.RY_INCORRECT_PIN, "密码不正确");
            _errorName.Add(RY3_DEFINE.RY_DF_SIZE, "指定的目录空间大小不够");
            _errorName.Add(RY3_DEFINE.RY_FILE_EXIST, "文件已存在");
            _errorName.Add(RY3_DEFINE.RY_UNSUPPORTED, "功能不支持或尚未建立文件系统");
            _errorName.Add(RY3_DEFINE.RY_FILE_NOT_FOUND, "未找到指定的文件");
            _errorName.Add(RY3_DEFINE.RY_ALREADY_OPENED, "卡已经被打开");
            _errorName.Add(RY3_DEFINE.RY_DIRECTORY_EXIST, "目录已存在");
            _errorName.Add(RY3_DEFINE.RY_CODE_RANGE, "虚拟机内存地址溢出");
            _errorName.Add(RY3_DEFINE.RY_INVALID_POINTER, "虚拟机错误的指针");
            _errorName.Add(RY3_DEFINE.RY_GENERAL_FILESYSTEM, "常规文件系统错误 ");
            _errorName.Add(RY3_DEFINE.RY_OFFSET_BEYOND, "文件偏移量超出文件大小");
            _errorName.Add(RY3_DEFINE.RY_FILE_TYPE_MISMATCH, "文件类型不匹配");
            _errorName.Add(RY3_DEFINE.RY_PIN_BLOCKED, "PIN码锁死");
            _errorName.Add(RY3_DEFINE.RY_INVALID_HANDLE, "无效的句柄");
            _errorName.Add(RY3_DEFINE.RY_ERROR_UNKNOWN, "未知的错误");

            _c51ErrorName = new Dictionary<uint, string>();
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_SUCCESS, "成功");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_UNKNOWN, "未知错误");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_INVALID_PARAMETER, "无效的参数");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_INVALID_ADDRESS, "无效的地址,虚拟机地址越界");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_INVALID_SIZE, "无效的长度");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_FILE_NOT_FOUND, "文件没找到");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_ACCESS_DENIED, "访问文件失败");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_FILE_SELECT, "文件打开个数已达上限");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_INVALID_HANDLE, "无效的文件句柄");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_FILE_OUT_OF_RANGE, "文件读写越界");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_FILE_TYPE_MISMATCH, "文件存在但类型不匹配");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_FILE_SIZE_MISMATCH, "文件存在但长度不匹配");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_NO_SPACE, "文件夹空间不足");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_FILE_EXIST, "文件或子目录已存在");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_INVALID_KEY_FORMAT, "无效的RSA密钥文件格式");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_KEY_LEN_MISMATCH, "用户传入的密钥长度与实际长度不匹配");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_RSA_INVALID_KEY_FILE, "文件类型不符合要求");
            _c51ErrorName.Add(RY3_DEFINE.RY_C51_RSA_ENC_DEC_FAILED, "RSA加密解密失败");
        }
    }

    public struct RY3_DateTime
    {
        public int tm_sec;     /* seconds after the minute - [0,59] */
        public int tm_min;     /* minutes after the hour - [0,59] */
        public int tm_hour;    /* hours since midnight - [0,23] */
        public int tm_mday;    /* day of the month - [1,31] */
        public int tm_mon;     /* months since January - [0,11] */
        public int tm_year;    /* years since 1900 */
        public int tm_wday;    /* days since Sunday - [0,6] */
        public int tm_yday;    /* days since January 1 - [0,365] */
        public int tm_isdst;   /* daylight savings time flag */
    };

    public class RY3_Result
    {
        public uint? ErrorID { get; set; }
        public object Result { get; set; }
    }

    #endregion



    public class RY3_RockeyModel_X86
    {
        #region 定义api
        private const string _dllName = @"Rockey3.dll";

        [DllImport(_dllName)]
        private static extern uint RY3_Find(string strVendorID, ref int iCount);

        [DllImport(_dllName)]
        private static extern uint RY3_Open(ref uint hHandle, int iIndex);

        [DllImport(_dllName)]
        private static extern uint RY3_VerifyDevPin(uint handle, string pInPin, ref int pRemainCount);

        [DllImport(_dllName)]
        private static extern uint RY3_Read(uint handle, int offset, byte[] pOutbuf, int len);

        [DllImport(_dllName)]
        private static extern uint RY3_Write(uint handle, int offset, string pInbuf, int len);

        [DllImport(_dllName)]
        private static extern uint RY3_ReadShare(uint handle, int offset, byte[] pbuf, int len);

        [DllImport(_dllName)]
        private static extern uint RY3_WriteShare(uint handle, int offset, byte[] pbuf, int len);

        [DllImport(_dllName)]
        private static extern uint RY3_LEDControl(uint handle, int flag);

        [DllImport(_dllName)]
        private static extern uint RY3_GetHardID(uint handle, byte[] pbuf);

        [DllImport(_dllName)]
        private static extern uint RY3_GetFreeSize(uint handle, ref int pSize);

        [DllImport(_dllName)]
        private static extern uint RY3_GenRandom(uint handle, int len_need, byte[] pOutbuf);

        [DllImport(_dllName)]
        private static extern uint RY3_ExecuteFile(uint handle, UInt16 FileID, byte[] pInBuf, int InSize, byte[] pOutBuf, ref int pOutSize);

        [DllImport(_dllName)]
        private static extern uint RY3_EraseAllFile(uint handle);

        [DllImport(_dllName)]
        private static extern uint RY3_MD5(uint handle, byte[] pBuf, int len, byte[] pMD5);

        [DllImport(_dllName)]
        private static extern uint RY3_SHA1(uint handle, byte[] pBuf, int len, byte[] pSHA1);


        [DllImport(_dllName)]
        private static extern uint RY3_Close(uint hHandle, bool bIsReset);

        //
        //设置时间限制
        //value是32位UTC时间或者用户可用小时数，0表示没有限制
        //policy=0表示使用UTC时间限制，policy=1表示限制用户可用小时数

        [DllImport(_dllName)]
        private static extern uint RY3_SetTimeLimit(uint handle, uint value, byte policy);

        //获取时间限制
        //DWORD WINAPI RY3_GetTimeLimit(RY_HANDLE handle,DWORD* value,BYTE* policy);
        [DllImport(_dllName)]
        private static extern uint RY3_GetTimeLimit(uint handle, ref uint value, ref byte policy);

        //获得锁中当前时间
        [DllImport(_dllName)]
        private static extern uint RY3_GetRTCTime(uint handle, ref RY3_DateTime pRTC);
        #endregion

        private string _sVendorID = "318B26E2";
        private string _sDef_PIN = "";
        private byte[] _bHardID = new byte[16];
        private byte[] _bVendorID = new byte[8];

        /// <summary>
        /// 初始化
        /// </summary>
        /// <param name="vendorID">公司加密狗代码(8字节)</param>
        /// <param name="PIN">加密狗密码（24字节）</param>
        public RY3_RockeyModel_X86(string vendorID, string PIN)
        {
            _sVendorID = vendorID;
            _sDef_PIN = PIN;
        }

        public RY3_RockeyModel_X86()
        {

        }

        /// <summary>
        /// 检测是否有本公司加密狗
        /// </summary>
        /// <returns>RY3_Result.Result 为bool 表示是否成功</returns>
        public RY3_Result WithRockey()
        {
            RY3_Result result = new RY3_Result();
            bool resultbool = false;
            uint iRes = 0;
            int iCount = 0;

            //按VendorID查找Rockey3，VendorID为8个字节的字符串。
            //找到该VendorID的Rockey3的个数返回到iCount中。
            iRes = RY3_Find(_sVendorID, ref iCount);
            if (iRes == RY3_DEFINE.RY_SUCCESS)
            {
                if (iCount >= 1)
                {
                    resultbool = true;
                }
            }
            else
            {
                result.ErrorID = iRes;
            }

            result.Result = resultbool;
            return result;
        }

        /// <summary>
        /// 将密码通过加密狗内程序加密
        /// </summary>
        /// <param name="password"></param>
        /// <returns></returns>
        public RY3_Result MakeMD5Password(string password)
        {
            RY3_Result result = new RY3_Result();
            string resulstr = string.Empty;
            ushort iFileNo = 0x1002;
            uint iRes = 0;
            uint hHandle = 0;
            int iCount = 0;
            bool isopen = false;

            //按VendorID查找Rockey3，VendorID为8个字节的字符串。
            //找到该VendorID的Rockey3的个数返回到iCount中。
            iRes = RY3_Find(_sVendorID, ref iCount);
            if (iRes != RY3_DEFINE.RY_SUCCESS)
            {
                result.ErrorID = iRes;
            }

            if (iRes == RY3_DEFINE.RY_SUCCESS && iCount >= 1)
            {
                //打开Rockey3, 打开找到的第一把Rockey3。
                //第二个参数为打开相同VendorID的Rockey3的索引，从1开始。当只插入一把锁时，这里给1；当插入多把锁时，这里分别给1，2 ...，表示打开不同的Rockey3。
                iRes = RY3_Open(ref hHandle, 1);
                if (iRes != RY3_DEFINE.RY_SUCCESS)
                {
                    result.ErrorID = iRes;
                }
                else
                {
                    isopen = true;
                }
            }

            if (iRes == RY3_DEFINE.RY_SUCCESS)
            {
                byte[] tText = Encoding.UTF8.GetBytes(password);
                byte[] outtext = new byte[16];
                int outtextSize = 16;
                //使用狗内程序
                iRes = RY3_ExecuteFile(hHandle, iFileNo, tText, (int)(tText.Length), outtext, ref outtextSize);

                if (iRes != RY3_DEFINE.RY_SUCCESS)
                {
                    result.ErrorID = iRes;
                }
                else
                {
                    resulstr = BytesToHEXString(outtext);
                }
            }

            if (isopen)
            {
                iRes = RY3_Close(hHandle, true);
                if (iRes != RY3_DEFINE.RY_SUCCESS)
                {
                    result.ErrorID = iRes;
                }
            }

            result.Result = resulstr;
            return result;
        }

        private string BytesToHEXString(byte[] byteString)
        {
            string result = string.Empty;
            string tempByte = string.Empty;
            for (int i = 0; i < byteString.Length; i++)
            {
                tempByte = string.Format("{0:X}", byteString[i]);
                if (tempByte.Length == 1)
                {
                    tempByte = "0" + tempByte;
                }
                result = result + tempByte;
            }

            return result;
        }

        /// <summary>
        /// 验证授权是否过期
        /// </summary>
        /// <returns>RY3_Result.Result 为bool 表示是否成功</returns>
        public RY3_Result IsAuthorizationDeadline()
        {
            RY3_Result result = new RY3_Result();
            bool resultbool = false;
            uint iRes = 0;
            uint hHandle = 0;
            int iCount = 0;
            uint value = 0;
            byte policy = 0;
            bool isopen = false;
            DateTime cos_date = DateTime.UtcNow;
            TimeSpan ts = new TimeSpan();

            //按VendorID查找Rockey3，VendorID为8个字节的字符串。
            //找到该VendorID的Rockey3的个数返回到iCount中。
            iRes = RY3_Find(_sVendorID, ref iCount);
            if (iRes != RY3_DEFINE.RY_SUCCESS)
            {
                result.ErrorID = iRes;
            }

            if (iRes == RY3_DEFINE.RY_SUCCESS && iCount>=1)
            {
                //打开Rockey3, 打开找到的第一把Rockey3。
                //第二个参数为打开相同VendorID的Rockey3的索引，从1开始。当只插入一把锁时，这里给1；当插入多把锁时，这里分别给1，2 ...，表示打开不同的Rockey3。
                iRes = RY3_Open(ref hHandle, 1);
                if (iRes != RY3_DEFINE.RY_SUCCESS)
                {
                    result.ErrorID = iRes;
                }
                else
                {
                    isopen = true;
                }
            }

            if (iRes == RY3_DEFINE.RY_SUCCESS)
            {
                //验证开发商PIN
                //iRes = RY3_VerifyDevPin(hHandle, _sDef_PIN, ref iCount);
                //if (iRes != RY3_DEFINE.RY_SUCCESS)
                //{
                //    result.ErrorID = iRes;
                //}

                //获得COS到期时间
                iRes = RY3_GetTimeLimit(hHandle, ref value, ref policy);
                if (iRes != RY3_DEFINE.RY_SUCCESS)
                {
                    result.ErrorID = iRes;
                }
                else
                {
                    //转换时间格式
                    if (0 == policy)
                    {
                        ts = new TimeSpan(0, 0, (int)value);
                        cos_date = new DateTime(1970, 1, 1) + ts;
                    }
                    else
                    {
                        //value 为剩余小时数
                        if (value > 0)
                        {
                            resultbool = true;
                        }
                    }
                }
            }

            if (iRes == RY3_DEFINE.RY_SUCCESS)
            {
                //加密锁内时间
                RY3_DateTime cos_time = new RY3_DateTime();
                iRes = RY3_GetRTCTime(hHandle, ref cos_time);
                if (iRes == RY3_DEFINE.RY_SUCCESS)
                {
                    
                    DateTime rockeydate = new DateTime(
                    year: cos_time.tm_year + 1900,
                    month: cos_time.tm_mon + 1,
                    day: cos_time.tm_mday,
                    hour: cos_time.tm_hour,
                    minute: cos_time.tm_min,
                    second: cos_time.tm_sec);

                    if (cos_date > rockeydate)
                    {
                        resultbool = true;
                    }
                }
                else
                {
                    result.ErrorID = iRes;
                }
            }

            if (isopen)
            {
                iRes = RY3_Close(hHandle, true);
                if (iRes != RY3_DEFINE.RY_SUCCESS)
                {
                    result.ErrorID = iRes;
                }
            }

            result.Result = resultbool;
            return result;
        }
    }
}
