using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace SiteFlow.Controllers;

[Authorize]
public class HomeController : Controller
{
    public IActionResult Index()
    {
        if (User.IsInRole("Admin") || User.IsInRole("Staff"))
            return RedirectToAction("Index", "Dashboard", new { area = "Admin" });
        if (User.IsInRole("Client"))
            return RedirectToAction("Index", "Dashboard", new { area = "Client" });
        return RedirectToAction("Login", "Account");
    }

    [AllowAnonymous]
    public IActionResult Error() => View();
}
