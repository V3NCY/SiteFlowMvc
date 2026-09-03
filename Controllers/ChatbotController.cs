using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace SiteFlow.Controllers;
[AllowAnonymous]
public class ChatbotController : Controller
{
    public IActionResult Index() => View();
}
