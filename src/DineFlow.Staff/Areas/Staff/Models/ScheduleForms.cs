using System.ComponentModel.DataAnnotations;
using DineFlow.Models;
namespace DineFlow.Areas.Staff.Models;

public class ShiftForm
{
    public int BranchId { get; set; }
    [Range(1,int.MaxValue)] public int EmployeeId { get; set; }
    [Required] public DateTime? Start { get; set; }
    [Required] public DateTime? End { get; set; }
}
public record SchedulePage(Branch? Branch, List<Branch> Choices, DateOnly Monday, List<Shift> Shifts, bool Personal);
