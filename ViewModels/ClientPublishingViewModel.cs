using SiteFlow.Models;

namespace SiteFlow.ViewModels;

public class ClientPublishingViewModel
{
    public ClientAccount Client { get; set; } = null!;
    public Website Website { get; set; } = null!;
    public bool CanPublish { get; set; }
    public string RoleLabel { get; set; } = string.Empty;
    public List<CmsPage> DraftPages { get; set; } = [];
    public List<PortalContentItem> DraftContent { get; set; } = [];
    public List<CmsPage> PublishedPages { get; set; } = [];
    public List<PortalContentItem> PublishedContent { get; set; } = [];
    public int DraftCount => DraftPages.Count + DraftContent.Count;
    public int PublishedCount => PublishedPages.Count + PublishedContent.Count;
}

public class ClientAssistantViewModel
{
    public string Type { get; set; } = "News";
    public string Topic { get; set; } = string.Empty;
    public string Audience { get; set; } = "Родители и посетители";
    public string Tone { get; set; } = "Ясен и официален";
    public string InstitutionType { get; set; } = "Друга институция";
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string BodyHtml { get; set; } = string.Empty;
    public bool HasDraft { get; set; }
    public bool CanEdit { get; set; }
    public bool AiConfigured { get; set; }
    public string AiModel { get; set; } = string.Empty;
    public string AiError { get; set; } = string.Empty;
    public List<AiDraftVariantViewModel> Variants { get; set; } = [];
}

public class AiDraftVariantViewModel
{
    public string Label { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string BodyHtml { get; set; } = string.Empty;
}
