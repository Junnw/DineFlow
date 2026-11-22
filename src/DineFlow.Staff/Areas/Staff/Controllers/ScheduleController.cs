using System.Data;
using System.Security.Claims;
using DineFlow.Areas.Staff.Models;
using DineFlow.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), AutoValidateAntiforgeryToken]
public class ScheduleController(PortalDb db, TimeProvider clock) : Controller
{
    private int Actor => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private static readonly TimeSpan Offset = TimeSpan.FromHours(8);
    private static DateTimeOffset Local(DateTime d) => new(DateTime.SpecifyKind(d,DateTimeKind.Unspecified), Offset);
    private IQueryable<Branch> Allowed() => db.Branches.Where(b=>b.IsActive &&
        (User.IsInRole("Owner") || db.StaffBranches.Any(m=>m.BranchId==b.Id && m.StaffAccountId==Actor && m.IsActive && m.Role=="Manager")));
    private IQueryable<StaffAccount> Employees(int branch) => db.StaffBranches.Where(m=>m.BranchId==branch && m.IsActive && m.StaffAccount.IsActive &&
        (m.Role=="Staff" || m.Role=="Manager")).Select(m=>m.StaffAccount);
    private async Task LoadChoices(int branch) => ViewBag.Employees=await Employees(branch).OrderBy(a=>a.Email).ToListAsync();
    [HttpGet]
    public async Task<IActionResult> Index(int? branchId,int? employeeId,DateOnly? week)
    {
        if (!ModelState.IsValid) return BadRequest();
        var personal=User.IsInRole("Staff");
        if (personal && ((employeeId.HasValue && employeeId!=Actor) || (branchId.HasValue && branchId.ToString()!=User.FindFirstValue("branch")))) return Forbid();
        var choices=personal ? new List<Branch>() : await Allowed().OrderBy(b=>b.Name).ToListAsync();
        var branch=choices.FirstOrDefault(b=>b.Id==branchId) ?? (!branchId.HasValue && User.IsInRole("Manager") ? choices.SingleOrDefault() : null);
        if (!personal && branch==null && (branchId.HasValue || User.IsInRole("Manager"))) return Forbid();
        ViewBag.Now = clock.GetUtcNow();
        var day=week ?? DateOnly.FromDateTime(clock.GetUtcNow().ToOffset(Offset).Date);
        if(day.Year is < 1900 or > 9900) return BadRequest();
        var monday=day.AddDays(-(((int)day.DayOfWeek+6)%7));
        var start=Local(monday.ToDateTime(TimeOnly.MinValue));
        var end=start.AddDays(7);
        var query=db.Shifts.AsNoTracking().Include(s=>s.Branch).Include(s=>s.Employee).Include(s=>s.Attendance).Where(s=>s.Start<end && s.End>start);
        var shifts=personal ? await query.Where(s=>s.EmployeeId==Actor).OrderBy(s=>s.Start).ToListAsync() :
            branch==null ? [] : await query.Where(s=>s.BranchId==branch.Id).OrderBy(s=>s.Start).ToListAsync();
        return View(new SchedulePage(branch,choices,monday,shifts,personal));
    }
    [HttpGet,Authorize(Roles="Owner,Manager")]
    public async Task<IActionResult> Create(int branchId)
    {
        if (!await Allowed().AnyAsync(b=>b.Id==branchId)) return Forbid();
        await LoadChoices(branchId);
        return View("Form",new ShiftForm{BranchId=branchId});
    }
    [HttpGet,Authorize(Roles="Owner,Manager")]
    public async Task<IActionResult> Edit(int id)
    {
        var s=await db.Shifts.FindAsync(id);
        if(s==null) return NotFound();
        if(!await Allowed().AnyAsync(b=>b.Id==s.BranchId)) return Forbid();
        if(s.Cancelled) return Conflict("Shift cancelled.");
        await LoadChoices(s.BranchId);
        ViewBag.ShiftId=id;
        return View("Form",new ShiftForm{BranchId=s.BranchId,EmployeeId=s.EmployeeId,Start=s.Start.ToOffset(Offset).DateTime,End=s.End.ToOffset(Offset).DateTime});
    }
    [HttpPost,Authorize(Roles="Owner,Manager")]
    public Task<IActionResult> Create(ShiftForm model) => Save(null,model);
    [HttpPost,Authorize(Roles="Owner,Manager")]
    public Task<IActionResult> Edit(int id,ShiftForm model) => Save(id,model);

    // Small branch rosters: serialize schedule writes before checking employee intervals.
    private Task LockSchedule() => db.Database.ExecuteSqlRawAsync("""
        DECLARE @result int;
        EXEC @result=sys.sp_getapplock @Resource='DineFlow.Schedule',@LockMode='Exclusive',@LockOwner='Transaction',@LockTimeout=10000;
        IF @result<0 THROW 51004,'Could not acquire schedule lock.',1;
        """);
    private async Task<IActionResult> Save(int? id,ShiftForm model)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await LockSchedule();
        if(!await Allowed().AnyAsync(b=>b.Id==model.BranchId)) return Forbid();
        var shift=id.HasValue ? await db.Shifts.FindAsync(id.Value) : new Shift{BranchId=model.BranchId};
        if(shift==null) return NotFound();
        if(shift.BranchId!=model.BranchId) return Forbid();
        if(id.HasValue && await db.Attendances.AnyAsync(a=>a.ShiftId==id.Value)) return Conflict("This shift is locked because attendance has been recorded.");
        if(shift.Cancelled) return Conflict("Shift cancelled.");
        if(!await Employees(model.BranchId).AnyAsync(a=>a.Id==model.EmployeeId)) return Forbid();
        if(model.Start.HasValue && model.End.HasValue)
        {
            if(model.Start.Value.Year is <1900 or >9900 || model.End.Value.Year is <1900 or >9900 || model.Start>=model.End)
                ModelState.AddModelError("End","Choose an end after the start within the supported calendar.");
            else {
                var start=Local(model.Start.Value); var end=Local(model.End.Value);
                if(await db.Shifts.AnyAsync(s=>s.Id!=shift.Id && s.EmployeeId==model.EmployeeId && !s.Cancelled && s.Start<end && s.End>start))
                    ModelState.AddModelError("Start","This employee already has an overlapping shift.");
                shift.Start=start; shift.End=end;
            }
        }
        if(!ModelState.IsValid){ViewBag.ShiftId=id;await LoadChoices(model.BranchId);return View("Form",model);}
        shift.EmployeeId=model.EmployeeId;
        if(!id.HasValue) db.Shifts.Add(shift);
        await db.SaveChangesAsync();await tx.CommitAsync();
        return Back(shift);
    }
    [HttpPost,Authorize(Roles="Owner,Manager")]
    public async Task<IActionResult> Cancel(int id,int branchId)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await LockSchedule();
        var shift=await db.Shifts.FindAsync(id);
        if(shift==null) return NotFound();
        if(shift.BranchId!=branchId || !await Allowed().AnyAsync(b=>b.Id==branchId)) return Forbid();
        if(await db.Attendances.AnyAsync(a=>a.ShiftId==id)) return Conflict("This shift is locked because attendance has been recorded.");
        shift.Cancelled=true;
        await db.SaveChangesAsync();await tx.CommitAsync();return Back(shift);
    }
    [HttpPost,Authorize(Roles="Staff")]
    public Task<IActionResult> CheckIn(int id) => RecordAttendance(id,true);

    [HttpPost,Authorize(Roles="Staff")]
    public Task<IActionResult> CheckOut(int id) => RecordAttendance(id,false);

    private async Task<IActionResult> RecordAttendance(int id,bool arriving)
    {
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await LockSchedule();
        var shift=await db.Shifts.Include(s=>s.Attendance).SingleOrDefaultAsync(s=>s.Id==id && s.EmployeeId==Actor);
        if(shift==null) return NotFound();
        var now=clock.GetUtcNow();
        var record=shift.Attendance;
        if(arriving && record==null)
        {
            if(shift.Cancelled || now<shift.Start || now>=shift.End)
                return Conflict("Check-in is available only during your scheduled shift.");
            db.Attendances.Add(new Attendance{ShiftId=id,CheckedIn=now});
        }
        if(!arriving)
        {
            if(record==null) return Conflict("Check in before checking out.");
            record.CheckedOut ??= now;
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return RedirectToAction(nameof(Index),new {week=shift.Start.ToOffset(Offset).ToString("yyyy-MM-dd")});
    }
    private IActionResult Back(Shift s)=>RedirectToAction(nameof(Index),new {branchId=s.BranchId,week=s.Start.ToOffset(Offset).ToString("yyyy-MM-dd")});
}
