using SageLightApplication.Views.ProjectManagement;
interface IProjectPage
{
    string ProjectModuleID { get;}
    string ProjectModulePath { get; }
    int ProjectID { get; }
}

interface IProjectControl
{    
    void CreateData();
    void ModifyData();
    void SaveData();
    void DeleteData();
    void RefreshData();
    void Dispose();
}