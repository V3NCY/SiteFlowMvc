using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class MaintenanceViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
}
