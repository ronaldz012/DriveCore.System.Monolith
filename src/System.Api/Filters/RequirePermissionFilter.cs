using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;
using Module.Auth.Application.Abstraction;

namespace System.Api.Filters;

// Tenant-wide permission check (users/roles/branches/tenants): not tied to a
// branch, decided by a single claim lookup against the session.
public class RequirePermissionFilter(
    string permission,
    ISessionStateService sessionState,
    ILogger<RequirePermissionFilter> logger) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var sessionResult = sessionState.GetSessionAsync();
        var userResult = sessionState.GetActorContext();
        if (!sessionResult.IsSuccess || !userResult.IsSuccess)
        {
            context.Result = new ObjectResult(new
            {
                StatusCode = StatusCodes.Status401Unauthorized,
                Message = "No se pudo autenticar la sesión."
            }) { StatusCode = StatusCodes.Status401Unauthorized };
            return;
        }

        if (sessionResult.Value.TenantWidePermissions.Contains(permission))
            return;

        logger.LogWarning(
            "Usuario {UserId} fue rechazado. Falta el permiso '{Permission}'",
            userResult.Value.UserId, permission);

        context.Result = new ObjectResult(new
        {
            StatusCode = StatusCodes.Status403Forbidden,
            Message = "No tiene el permiso necesario para realizar esta acción.",
            Details = $"Se requiere el permiso '{permission}'."
        }) { StatusCode = StatusCodes.Status403Forbidden };
    }
}
