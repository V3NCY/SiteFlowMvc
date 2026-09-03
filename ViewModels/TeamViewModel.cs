using SiteFlow.Models;
namespace SiteFlow.ViewModels;
public class TeamViewModel
{
    public List<ApplicationUser> Staff { get; set; } = new();
    public List<TeamOrder> Orders { get; set; } = new();
    public List<ClientAccount> Clients { get; set; } = new();
}
