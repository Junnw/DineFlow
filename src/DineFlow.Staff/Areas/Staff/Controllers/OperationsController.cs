using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff")]
[Microsoft.AspNetCore.Authorization.Authorize(Roles = "Owner,Manager,Staff")]
public class OperationsController : Controller
{
    public IActionResult Index() => View();
}
