using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class AdminSearchViewModel
{
    public string Query { get; set; } = string.Empty;
    public string Scope { get; set; } = "all";
    public List<AdminSearchResult> Results { get; set; } = new();
    public List<SavedAdminSearch> SavedSearches { get; set; } = new();
}

public class AdminSearchResult
{
    public string Type { get; set; } = string.Empty;
    public string TypeLabel { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Subtitle { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Accent { get; set; } = "neutral";
}
