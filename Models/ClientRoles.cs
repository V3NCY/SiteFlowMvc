namespace SiteFlow.Models;

public static class ClientRoles
{
    public const string SiteOwner = "Site Owner";
    public const string ClientAdmin = "Client Admin";
    public const string Editor = "Editor";
    public const string Viewer = "Viewer";

    public static readonly string[] AssignableRoles = { ClientAdmin, Editor, Viewer };

    public static string Label(string role) => role switch
    {
        SiteOwner => "Главен клиентски админ",
        ClientAdmin => "Клиентски админ",
        Editor => "Редактор",
        Viewer => "Наблюдател",
        _ => role
    };

    public static bool CanManageUsers(string role) => role is SiteOwner or ClientAdmin;
    public static bool CanEditContent(string role) => role is SiteOwner or ClientAdmin or Editor;
    public static bool CanPublish(string role) => role is SiteOwner or ClientAdmin;
}
