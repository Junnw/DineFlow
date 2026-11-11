using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => View();
}
