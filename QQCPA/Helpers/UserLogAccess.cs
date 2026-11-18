namespace QQCPA.Helpers;

public static class UserLogAccess
{
    public const string ModuleId = "008014";

    public static bool CanView =>
        Session.CurrentUser?.LoginName == "admin" || Session.HasPermission(ModuleId);
}
