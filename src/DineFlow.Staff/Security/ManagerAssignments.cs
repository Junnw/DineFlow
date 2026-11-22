using DineFlow.Models;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Security;

public static class ManagerAssignments
{
    // All assignment writers take this transaction-owned lock before reading membership.
    // The filtered unique indexes also enforce both limits for other database writers.
    public static Task Lock(PortalDb db) => db.Database.ExecuteSqlRawAsync("""
        DECLARE @result int;
        EXEC @result = sys.sp_getapplock @Resource='DineFlow.ManagerAssignment',
            @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=10000;
        IF @result < 0 THROW 51003, 'Manager assignment lock unavailable.', 1;
        """);

    public static async Task<string?> Change(PortalDb db, int branchId, int expectedId, int incomingId)
    {
        if (!await db.Branches.AnyAsync(b=>b.Id==branchId && b.IsActive)) return "Select an active branch.";
        var current=await db.StaffBranches.SingleOrDefaultAsync(m=>m.BranchId==branchId && m.IsActive && m.Role=="Manager");
        if ((current?.StaffAccountId ?? 0)!=expectedId) return "The branch manager changed. Reload Team.";
        if (incomingId==expectedId) return "Choose a different assignment.";
        StaffBranch? next=null;
        if (incomingId!=0)
        {
            if (!await db.StaffAccounts.AnyAsync(a=>a.Id==incomingId && a.IsActive) ||
                await db.Ownerships.AnyAsync(o=>o.OwnerStaffAccountId==incomingId)) return "Choose an active employee.";
            if (await db.StaffBranches.AnyAsync(m=>m.StaffAccountId==incomingId && m.IsActive && m.Role=="Manager"))
                return "This employee already manages a branch.";
            next=await db.StaffBranches.FindAsync(incomingId,branchId);
            next ??= new StaffBranch { StaffAccountId=incomingId, BranchId=branchId };
        }
        if (current!=null)
        {
            current.Role="Staff";
            await db.SaveChangesAsync();
        }
        if (next!=null)
        {
            next.Role="Manager";
            next.IsActive=true;
            if (db.Entry(next).State==EntityState.Detached) db.StaffBranches.Add(next);
            await db.SaveChangesAsync();
        }
        return null;
    }
}
