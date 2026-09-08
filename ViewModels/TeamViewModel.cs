using SiteFlow.Models;
namespace SiteFlow.ViewModels;
public class TeamViewModel
{
    public bool CanManageRights { get; set; }
    public List<ApplicationUser> Staff { get; set; } = new();
    public List<TeamOrder> Orders { get; set; } = new();
    public List<TeamOrder> ArchivedOrders { get; set; } = new();
    public List<ClientAccount> Clients { get; set; } = new();
    public Dictionary<string, string> RoleByUserId { get; set; } = new();
    public HashSet<string> SuperAdminUserIds { get; set; } = new();
}
