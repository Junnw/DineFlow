using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Display.Controllers;

[Area("Display")]
public class BoardController : Controller
{
    public IActionResult Index() => View();
}
