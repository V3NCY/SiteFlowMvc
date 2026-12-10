using SiteFlow.Models;
using SiteFlow.Services;

namespace SiteFlow.ViewModels;

/// <summary>The package card shown in a site's dossier.</summary>
public class SitePackageCardViewModel
{
    public Website Website { get; set; } = null!;
    public SitePackage? Package { get; set; }
    public CorrectionUsage? Usage { get; set; }
    public List<FormSubmission> Corrections { get; set; } = new();
    public List<SiteExtraCharge> Extras { get; set; } = new();
    public DateTime? PaidThroughDate { get; set; }
    public string ReturnUrl { get; set; } = string.Empty;
}

public class PackagesIndexViewModel
{
    public string Tab { get; set; } = "packages";
    public string Query { get; set; } = string.Empty;
    public List<SitePackage> Packages { get; set; } = new();
    public Dictionary<int, CorrectionUsage> Usage { get; set; } = new();
    public List<PackageCorrectionRow> Corrections { get; set; } = new();
    public List<SiteExtraCharge> Extras { get; set; } = new();
    public List<Website> WithoutPackage { get; set; } = new();
    public Dictionary<string, int> PlanCounts { get; set; } = new();
    public decimal MonthlyTotal { get; set; }
    public decimal ExtrasUnpaid { get; set; }
    public int OpenCorrections { get; set; }
    public int LateCorrections { get; set; }
}

public class PackageCorrectionRow
{
    public FormSubmission Submission { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public SitePackage? Package { get; set; }
    public DateTime? DueDate { get; set; }
    public bool OverLimit { get; set; }
    public bool IsLate => DueDate.HasValue && DueDate.Value.Date < DateTime.Today;
}

public class ClientCorrectionsViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public SitePackage? Package { get; set; }
    public CorrectionUsage? Usage { get; set; }
    public List<FormSubmission> History { get; set; } = new();
    public List<SiteExtraCharge> Extras { get; set; } = new();
}
