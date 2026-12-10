using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SiteFlow.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = "Admin,Staff")]
public class SiteQualityController : Controller
{
    [HttpGet("/Admin/SiteQuality")]
    public IActionResult Index() => View();
}
