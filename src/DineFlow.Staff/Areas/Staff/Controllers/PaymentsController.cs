using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff")]
public class PaymentsController : Controller
{
    public IActionResult Index() => View();
}
