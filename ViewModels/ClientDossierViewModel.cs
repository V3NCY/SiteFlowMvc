using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class ClientDossierViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public WebsiteRequest? Request { get; set; }
    public ManagedSiteProfile? ManagedProfile { get; set; }
    public List<PaymentRecord> PaymentHistory { get; set; } = new();
    public List<TeamOrder> Tasks { get; set; } = new();
    public List<ApplicationUser> Staff { get; set; } = new();
    public List<ClientMembership> ClientUsers { get; set; } = new();
    public List<MediaAsset> Files { get; set; } = new();
    public List<ClientDossierActivityViewModel> Activities { get; set; } = new();
    public int CurrentStage { get; set; }
    public bool IsCompleted { get; set; }
    public DateTime? ProjectDeadlineUtc { get; set; }
    public List<ClientServiceSubscription> Services { get; set; } = new();
    public List<ServiceOffering> ServiceCatalog { get; set; } = new();
    public int SiteCredentialCount { get; set; }
    public ContractTermination? Termination { get; set; }
    public SitePackageCardViewModel PackageCard { get; set; } = new();
}

public class ClientDossierActivityViewModel
{
    public string ActorName { get; set; } = string.Empty;
    public string ActorClass { get; set; } = "owner-default";
    public string Description { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; }
}
