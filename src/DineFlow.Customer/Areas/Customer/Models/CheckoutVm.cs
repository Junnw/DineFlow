using System.ComponentModel.DataAnnotations;

namespace DineFlow.Areas.Customer.Models;

public class CheckoutVm
{
    [Required(ErrorMessage = "Choose dine-in or takeaway.")]
    [EnumDataType(typeof(CheckoutMode))]
    public CheckoutMode? Mode { get; set; }
}
