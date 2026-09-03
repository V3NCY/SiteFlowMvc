using System.ComponentModel.DataAnnotations;
namespace SiteFlow.ViewModels;
public class ChatbotSubmitViewModel
{
    [Required] public string CompanyName { get; set; } = string.Empty;
    public string NeispuoCode { get; set; } = string.Empty;
    public string ContactName { get; set; } = string.Empty;
    [Required, EmailAddress] public string Email { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string WebsiteType { get; set; } = string.Empty;
    public string DomainChoice { get; set; } = string.Empty;
    public string DomainName { get; set; } = string.Empty;
    public string Languages { get; set; } = "Български + Английски";
    public string Notes { get; set; } = string.Empty;
    public int? WebsiteTemplateId { get; set; }
}
