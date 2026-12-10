using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class PaymentsViewModel
{
    public List<PaymentSiteRowViewModel> Sites { get; set; } = new();
    public string Query { get; set; } = string.Empty;
    public string Status { get; set; } = "all";
    public int PaidCount { get; set; }
    public int DueSoonCount { get; set; }
    public int OverdueCount { get; set; }
    public int UnknownCount { get; set; }
    public Dictionary<int, ContractTermination> Terminations { get; set; } = new();
}

public class PaymentSiteRowViewModel
{
    public ManagedSiteProfile Profile { get; set; } = null!;
    public string Status { get; set; } = "unknown";
    public string StatusLabel { get; set; } = "За проверка";
    public int? DaysUntilDue { get; set; }
}
