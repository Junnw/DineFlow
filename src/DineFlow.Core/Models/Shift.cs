using Microsoft.EntityFrameworkCore;
namespace DineFlow.Models;

[Index(nameof(EmployeeId),nameof(Start))]
public class Shift
{
    public int Id { get; set; }
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public int EmployeeId { get; set; }
    public StaffAccount Employee { get; set; } = null!;
    public DateTimeOffset Start { get; set; }
    public DateTimeOffset End { get; set; }
    public Attendance? Attendance { get; set; }
    public bool Cancelled { get; set; }
}

public class Attendance
{
    [System.ComponentModel.DataAnnotations.Key]
    public int ShiftId { get; set; }
    public DateTimeOffset CheckedIn { get; set; }
    public DateTimeOffset? CheckedOut { get; set; }
}
