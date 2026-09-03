using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;

namespace SiteFlow.Models;

public class ApplicationUser : IdentityUser
{
    [MaxLength(120)] public string DisplayName { get; set; } = string.Empty;
    [MaxLength(80)] public string Department { get; set; } = string.Empty;
    [MaxLength(80)] public string JobTitle { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}
