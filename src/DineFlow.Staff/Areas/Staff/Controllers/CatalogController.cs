using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff")]
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager")]
public class CatalogController : Controller
{
    public IActionResult Index() => View();
}
