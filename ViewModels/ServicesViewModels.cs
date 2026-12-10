using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class AdminServicesViewModel
{
    public string Tab { get; set; } = "requests";
    public string? Query { get; set; }
    public List<ClientServiceSubscription> Subscriptions { get; set; } = new();
    public Dictionary<int, int> WebsiteByClient { get; set; } = new();
    public int RequestsCount { get; set; }
    public int ActiveCount { get; set; }
    public int ExpiringCount { get; set; }
    public int SuspendedCount { get; set; }
    public decimal MonthlyRevenue { get; set; }
    public int GraceDays { get; set; }
}

public class AdminServiceCatalogViewModel
{
    public List<ServiceOffering> Offerings { get; set; } = new();
    public Dictionary<int, int> ActiveCounts { get; set; } = new();
    public ServiceOffering? Editing { get; set; }
}

public class ClientServicesViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public List<ServiceOffering> Catalog { get; set; } = new();
    public List<ClientServiceSubscription> Subscriptions { get; set; } = new();
    public bool CanManage { get; set; }
    public string? HighlightFeature { get; set; }
}

public class ClientServicesPanelViewModel
{
    public int ClientId { get; set; }
    public string ReturnUrl { get; set; } = string.Empty;
    public List<ClientServiceSubscription> Subscriptions { get; set; } = new();
    public List<ServiceOffering> Catalog { get; set; } = new();
}

public class SiteAccountsViewModel
{
    public Website Website { get; set; } = null!;
    public ClientAccount Client { get; set; } = null!;
    public List<ClientMembership> Members { get; set; } = new();
    public List<SiteCredential> Credentials { get; set; } = new();
    public List<ImportedCredentialRow> Imported { get; set; } = new();
    public bool ImportedError { get; set; }
    public List<CmsAuditEntry> AccessLog { get; set; } = new();
    public bool CanRevealSecrets { get; set; }
    public string? OneTimePassword { get; set; }
    public string? OneTimePasswordFor { get; set; }
}

public class ImportedCredentialRow
{
    public string Key { get; set; } = string.Empty;
    public bool IsSecret { get; set; }
    /// <summary>Plain value for non-secret fields (usernames); empty for secrets, which are revealed on demand.</summary>
    public string Value { get; set; } = string.Empty;
}

public class TerminationsBoardViewModel
{
    public List<ContractTermination> Items { get; set; } = new();
    public bool ShowWithdrawn { get; set; }
    public int OpenCount { get; set; }
    public int DueIn14 { get; set; }
    public int Overdue { get; set; }
    public int WithdrawnLast90 { get; set; }
    public decimal MonthlyAtRisk { get; set; }
    public Dictionary<int, string> FeeText { get; set; } = new();
}
