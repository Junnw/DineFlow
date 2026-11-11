using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff")]
public class HistoryController : Controller
{
    public IActionResult Index() => View();
}
