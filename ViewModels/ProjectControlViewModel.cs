using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class ProjectControlViewModel
{
    public Website Website { get; set; } = null!;
    public WebsiteRequest? Request { get; set; }
    public List<Website> Websites { get; set; } = new();
    public List<ApplicationUser> Staff { get; set; } = new();
    public List<RehearsalCheckViewModel> Checks { get; set; } = new();
    public List<ProjectBlockerViewModel> Blockers { get; set; } = new();
    public List<ProjectProtocolItemViewModel> Protocol { get; set; } = new();
    public List<FormSubmission> ClientFeedback { get; set; } = new();
    public List<TeamHandoff> ActiveCoverages { get; set; } = new();
    public int Score { get; set; }
    public DateTime? LastRehearsalAtUtc { get; set; }
    public bool CanRunRehearsal { get; set; }
    public bool CanManageCoverage { get; set; }
    public string PreviewUrl { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
}

public class RehearsalCheckViewModel
{
    public string Key { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Team { get; set; } = string.Empty;
    public bool Passed { get; set; }
    public bool IsCritical { get; set; }
}

public class ProjectBlockerViewModel
{
    public string Level { get; set; } = "warning";
    public string Title { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
}

public class ProjectProtocolItemViewModel
{
    public string Kind { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Actor { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; }
}

public class ClientApprovalViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public List<FormSubmission> Feedback { get; set; } = new();
    public string PreviewUrl { get; set; } = string.Empty;
}
