using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Customer.Controllers;

[Area("Customer")]
public class BrowseController : Controller
{
    public IActionResult Index() => View();

    public IActionResult Menu() => View();

    public IActionResult Basket() => View();
}
