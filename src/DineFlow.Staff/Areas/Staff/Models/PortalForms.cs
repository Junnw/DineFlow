using System.ComponentModel.DataAnnotations;

namespace DineFlow.Areas.Staff.Models;

public class LoginVm
{
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, DataType(DataType.Password), StringLength(128)] public string Password { get; set; } = "";
    [Range(0, int.MaxValue)] public int BranchId { get; set; }
}
public class InviteVm
{
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, RegularExpression("^(Manager|Staff)$")] public string Role { get; set; } = "Staff";
    [Range(1, int.MaxValue)] public int BranchId { get; set; }
}
public class AcceptVm
{
    [Required, StringLength(64, MinimumLength = 64)] public string Token { get; set; } = "";
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 15), DataType(DataType.Password)]
    public string Password { get; set; } = "";
}
