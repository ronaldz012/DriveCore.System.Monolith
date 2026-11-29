using Common.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Auth.Login;

public class Login(SignInManager<AuthUser> signInManager, IAuthDbContext context)
{
    public async Task<Result<bool>> Execute(LoginRequest dto)
    {
        var normalizedEmail = dto.Email.Trim().ToUpperInvariant();

        var user = await context.AuthUsers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail);

        // Generic response: never reveal whether the email exists.
        if (user is null)
            return LoginErrors.InvalidCredentials;

        if (!user.IsActive)
            return LoginErrors.InvalidCredentials;

        if (user.Status == UserStatus.PendingPasswordSetup)
            return LoginErrors.PasswordSetupRequired;

        var result = await signInManager.PasswordSignInAsync(
            user, dto.Password, isPersistent: true, lockoutOnFailure: true);

        if (result.IsLockedOut)
            return LoginErrors.LockedOut;

        if (!result.Succeeded)
            return LoginErrors.InvalidCredentials;

        return true;
    }
}

public class LoginRequest
{
    public string Email { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

public static class LoginErrors
{
    public static readonly Error InvalidCredentials = new(ErrorCode.Unauthorized, "Email o contraseña incorrectos.");
    public static readonly Error PasswordSetupRequired = new(ErrorCode.ValidationError, "Debe establecer su contraseña antes de ingresar.");
    public static readonly Error LockedOut = new(ErrorCode.Forbidden, "Cuenta bloqueada por intentos fallidos. Intente más tarde.");
}
