<%@ WebHandler Language="C#" Class="HttpFileFinderHandler" %>
using System;
using System.Web;
using System.IO;
using System.Text;
using System.Web.Hosting;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.Serialization.Json;
using SageLightApplication.Lib.Definitions;

/// <summary>
/// 实现文件遍历/文件删除/新建文件夹管理功能
/// </summary>
public class HttpFileFinderHandler : IHttpHandler
{
    private string _relativePath;//目录路径
    private string _name;//文件或文件夹名称
    private string _parameters;//自定义参数
    private string _action;//操作类型
    private HttpContext _httpContext;
    
    StreamWriter _debugFileStreamWriter;
    TextWriterTraceListener _debugListener;
    
    /// <summary>
    /// Start method
    /// </summary>
    /// <param name="context"></param>
    public void ProcessRequest(HttpContext context)
    {
        _httpContext = context;
        if (context.Request.Params.Count <= 1)
            throw new ArgumentException("Invalid request");

        try
        {
            StartDebugListener();

            GetQueryStringParameters();
            string currentFolder = GetCurrentFolder();

            if (!Directory.Exists(currentFolder))
            {//目录存在
                new DirectoryInfo(currentFolder).Create();
            }
            string resonseContent = string.Empty;
            switch (_action)
            {
                case "1"://遍历目录文件/文件夹
                    resonseContent = ToJsonString(GetDirectoryContents(currentFolder));
                    break;
                case "2"://新建文件夹
                    resonseContent = ToJsonString(CreateFolder(currentFolder, _name));
                    break;
                case "3"://删除文件夹
                    resonseContent = ToJsonString(DeleteFolder(currentFolder, _name));
                    break;
                case "4"://删除文件
                    resonseContent = ToJsonString(DeleteFile(currentFolder, _name));
                    break;
            }
            context.Response.ContentType = "text/plain";
            context.Response.Write(resonseContent);
        }
        catch (Exception e)
        {
            Debug.WriteLine(e.ToString());
            throw;
        }
        finally
        {            
        }
    }   
    
        
    /// <summary>
    /// 获得查询参数
    /// </summary>
    private void GetQueryStringParameters()
    {
        _relativePath = _httpContext.Request.QueryString["path"];
        _action = _httpContext.Request.QueryString["action"];
        _name = _httpContext.Request.QueryString["name"];
        _parameters = _httpContext.Request.QueryString["param"];
    }

    /// <summary>
    /// 将一个Object类序列化为Json字符串
    /// </summary>
    /// <param name="ToJsonObject"></param>
    /// <returns></returns>
    public string ToJsonString(object ToJsonObject)
    {
        using (MemoryStream ms = new MemoryStream())
        {
            DataContractJsonSerializer serializer = new DataContractJsonSerializer(ToJsonObject.GetType());
            serializer.WriteObject(ms, ToJsonObject);
            StringBuilder sb = new StringBuilder();
            sb.Append(Encoding.UTF8.GetString(ms.ToArray()));
            return sb.ToString();
        }
    }

    /// <summary>
    /// 获得当前目录信息
    /// </summary>
    /// <returns></returns>
    protected virtual string GetCurrentFolder()
    {
        string temp = System.Configuration.ConfigurationManager.AppSettings["UploadFolder"];
        if (string.IsNullOrEmpty(temp))
            temp = "Upload";
        string folder = @HostingEnvironment.ApplicationPhysicalPath + "/" + temp + "/" + _relativePath;
        return folder;
    }

    /// <summary>
    /// 获得该目录的子目录和文件内容
    /// </summary>
    /// <param name="currentFolder"></param>
    /// <returns></returns>
    private DirectoryContents GetDirectoryContents(string currentFolder)
    {
        DirectoryInfo theFolder = new DirectoryInfo(currentFolder);
        DirectoryContents directoryContents = new DirectoryContents();

        foreach (DirectoryInfo folder in theFolder.GetDirectories())
        {//遍历当前目录的子目录
            directoryContents.DirectoryList.Add(new DirectoryContent()
            {
                Type = Constants.DirectoryType.Folder,
                Directory = _relativePath,
                Name = folder.Name,
                CreateTime=folder.CreationTime
            });
        }

        foreach (FileInfo file in theFolder.GetFiles())
        {//遍历当前目录的文件
            directoryContents.DirectoryList.Add(new DirectoryContent()
            {
                Type = Constants.DirectoryType.File,
                Directory = _relativePath,
                Name = file.Name,
                Extension = file.Extension,
                Length = file.Length,
                CreateTime=file.CreationTime
            });
        }

        return directoryContents;
    }

    /// <summary>
    /// 创建文件夹
    /// </summary>
    /// <param name="currentFolder"></param>
    /// <param name="folderName"></param>
    /// <returns></returns>
    private string CreateFolder(string currentFolder,string folderName)
    {
        DirectoryInfo newFolder = new DirectoryInfo(Path.Combine(currentFolder,folderName));
        if (!newFolder.Exists)
        {
            newFolder.Create();
        }
        return "true";
    }

    /// <summary>
    /// 删除文件夹
    /// </summary>
    /// <param name="currentFolder"></param>
    /// <param name="folderName"></param>
    /// <returns></returns>
    private string DeleteFolder(string currentFolder, string folderName)
    {
        DirectoryInfo theFolder = new DirectoryInfo(Path.Combine(currentFolder, folderName));
        if (theFolder.Exists)
        {
            theFolder.Delete(true);
        }
        return "true";
    }
        
    /// <summary>
    /// 删除文件
    /// </summary>
    /// <param name="currentFolder"></param>
    /// <param name="fileName"></param>
    /// <returns></returns>
    private string DeleteFile(string currentFolder, string fileName)
    {
        FileInfo theFile = new FileInfo(Path.Combine(currentFolder, fileName));
        if (theFile.Exists)
        {
            theFile.Delete();
        }
        return "true";
    }
    
    /// <summary>
    /// IHttpHandler接口方法
    /// </summary>
    public bool IsReusable {
        get {
            return true;
        }
    }

    /// <summary>
    /// Write debug output to a textfile in debug mode
    /// </summary>
    [Conditional("DEBUG")]
    private void StartDebugListener()
    {
        try
        {
            _debugFileStreamWriter = System.IO.File.AppendText("debug.txt");
            _debugListener = new TextWriterTraceListener(_debugFileStreamWriter);
            Debug.Listeners.Add(_debugListener);
        }
        catch
        {
        }
    }

    /// <summary>
    /// Clean up the debug listener
    /// </summary>
    [Conditional("DEBUG")]
    private void StopDebugListener()
    {
        try
        {
            Debug.Flush();
            _debugFileStreamWriter.Close();
            Debug.Listeners.Remove(_debugListener);
        }
        catch
        {
        }
    }
}