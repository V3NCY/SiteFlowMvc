using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class AiOperationsViewModel
{
    public int AttentionCount { get; set; }
    public int InProgressCount { get; set; }
    public int ReadyForQaCount { get; set; }
    public int ReadyToLaunchCount { get; set; }
    public bool CanManageDesign { get; set; }
    public bool CanManageInfrastructure { get; set; }
    public List<AiAttentionItem> AttentionItems { get; set; } = new();
    public List<AiProjectRow> Projects { get; set; } = new();
    public AiProjectFocus? Focus { get; set; }
}

public class AiAttentionItem
{
    public string Level { get; set; } = "info";
    public string Kind { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Timing { get; set; } = string.Empty;
    public string ActionLabel { get; set; } = "Отвори";
    public string Url { get; set; } = string.Empty;
    public int Priority { get; set; }
}

public class AiProjectFocus
{
    public int RequestId { get; set; }
    public int? WebsiteId { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Template { get; set; } = string.Empty;
    public int Progress { get; set; }
    public int PageCount { get; set; }
    public int MediaCount { get; set; }
    public int DocumentCount { get; set; }
    public int DraftCount { get; set; }
    public int MissingSeoCount { get; set; }
    public int MissingAltCount { get; set; }
    public string Recommendation { get; set; } = string.Empty;
    public string NextAction { get; set; } = string.Empty;
    public string ProjectUrl { get; set; } = string.Empty;
    public string BriefUrl { get; set; } = string.Empty;
    public string? MigrationUrl { get; set; }
    public string? CmsUrl { get; set; }
    public string? EditorUrl { get; set; }
    public List<AiProjectStage> Stages { get; set; } = new();
}

public class AiProjectStage
{
    public string Name { get; set; } = string.Empty;
    public string State { get; set; } = "next";
    public string StateLabel { get; set; } = "Предстои";
    public string Owner { get; set; } = string.Empty;
}

public class AiProjectRow
{
    public int RequestId { get; set; }
    public string Client { get; set; } = string.Empty;
    public string Stage { get; set; } = string.Empty;
    public string StageClass { get; set; } = string.Empty;
    public int Progress { get; set; }
    public string Due { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public bool IsSelected { get; set; }
}
