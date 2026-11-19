using DineFlow.Areas.Customer.Models;
using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Areas.Customer.Controllers;

[Area("Customer")]
public class CheckoutController : Controller
{
    [HttpGet]
    public IActionResult Index() => View(new CheckoutVm());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Index(CheckoutVm model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        return model.Mode == CheckoutMode.Takeaway ? RedirectToAction("Index", "Takeaway") : View("Details", model.Mode!.Value);
    }

    [HttpGet]
    public IActionResult Status() => View();
}
