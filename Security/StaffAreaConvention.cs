using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DineFlow.Security;

public class StaffAreaConvention : IControllerModelConvention
{
    public void Apply(ControllerModel controller)
    {
        if (!controller.RouteValues.TryGetValue("area", out var area) || area != "Staff") return;
        controller.Filters.Add(new RequireHttpsAttribute());
        controller.Filters.Add(new AuthorizeFilter(
            new AuthorizationPolicyBuilder("StaffCookie")
                .RequireAuthenticatedUser().RequireRole("Owner", "Manager", "Staff").Build()));
    }
}
