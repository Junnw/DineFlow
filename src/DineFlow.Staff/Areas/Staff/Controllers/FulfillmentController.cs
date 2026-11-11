using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff")]
public class FulfillmentController : Controller
{
    public IActionResult Index() => View();
}
