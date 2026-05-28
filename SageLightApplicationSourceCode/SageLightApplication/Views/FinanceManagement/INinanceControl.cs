interface INinanceControl
{
    // 模块子编号（如001），模块编号 = 父模块编号+子编号
    string ModuleSubID { get; }
    //实际收款编号 
    int RealCollectionID { get; set; }
    //创建数据
    void CreateData();
    //修改数据
    void ModifyData();
    //保存数据
    void SaveData();
    //删除数据
    bool DeleteData();
    //刷新数据
    void RefreshData();
    //释放资源
    void Release();
    //启动项目
    void StartProject();
    //流转项目
    void SetFlowProject();
    //取消
    void Cancel();

}

