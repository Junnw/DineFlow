using System.Security.Claims;

namespace DineFlow.Areas.Staff.Models;

public abstract class PortalPresentation
{
    public abstract string Layout { get; }
    public abstract string Title { get; }
    public abstract string[] Controllers { get; }

    public static PortalPresentation For(ClaimsPrincipal user)
    {
        if (user.IsInRole("Owner")) return new OwnerPresentation();
        if (user.IsInRole("Manager")) return new ManagerPresentation();
        return new StaffPresentation();
    }
}
public sealed class OwnerPresentation : PortalPresentation
{
    public override string Layout => "_OwnerLayout";
    public override string Title => "Owner workspace";
    public override string[] Controllers => ["Catalog", "Home", "Schedule", "Team", "Ownership", "Operations", "Fulfillment", "Payments", "History", "Recovery"];
}
public sealed class ManagerPresentation : PortalPresentation
{
    public override string Layout => "_ManagerLayout";
    public override string Title => "Manager workspace";
    public override string[] Controllers => ["Home", "Schedule", "Team", "Operations", "Fulfillment", "Payments", "History", "Recovery"];
}
public sealed class StaffPresentation : PortalPresentation
{
    public override string Layout => "_StaffLayout";
    public override string Title => "Staff workspace";
    public override string[] Controllers => ["Operations", "Home", "Schedule", "Fulfillment", "Payments", "History", "Recovery"];
}
