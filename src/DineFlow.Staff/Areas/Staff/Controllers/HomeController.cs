using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff")]
public class HomeController : Controller
{
    public IActionResult Index() => User.IsInRole("Owner") ? RedirectToAction("Index", "Catalog") : User.IsInRole("Staff") ? RedirectToAction("Index", "Operations") : View();
}
