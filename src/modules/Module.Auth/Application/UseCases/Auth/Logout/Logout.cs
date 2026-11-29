using Microsoft.AspNetCore.Identity;
using Module.Auth.Domain.Entities;

namespace Module.Auth.Application.UseCases.Auth.Logout;

public class Logout(SignInManager<AuthUser> signInManager)
{
    public async Task Execute()
    {
        await signInManager.SignOutAsync();
    }
}
