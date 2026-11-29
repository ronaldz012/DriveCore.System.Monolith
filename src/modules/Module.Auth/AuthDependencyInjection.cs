using Common.Contracts.authentication;
using Common.Contracts.branches;
using Common.Contracts.Seeder;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Module.Auth.Application.Abstraction;
using Module.Auth.Application.UseCases.Branches;
using Module.Auth.Application.UseCases.Branches.CreateBranch;
using Module.Auth.Application.UseCases.Branches.GetBranches;
using Module.Auth.Application.UseCases.Branches.UpdateBranch;
using Module.Auth.Application.UseCases.Branches.ToggleBranchStatus;
using Module.Auth.Application.UseCases.Branches.GetBranchDetails;
using Module.Auth.Application.UseCases.Branches.GetBranchTypes;
using Module.Auth.Application.UseCases.Branches.SetBranchCompleteness;
using Module.Auth.Application.UseCases.Features;
using Module.Auth.Application.UseCases.Roles;
using Module.Auth.Application.UseCases.Tenant;
using Module.Auth.Application.UseCases.Tenant.Create;
using Module.Auth.Application.UseCases.TenantDatabases;
using Module.Auth.Application.UseCases.TenantDatabases.Get;
using Module.Auth.Application.UseCases.TenantDatabases.GetById;
using Module.Auth.Application.UseCases.Users;
using Module.Auth.Application.UseCases.Users.CreateUser;
using Module.Auth.Application.UseCases.Users.GetAllUsers;
using Module.Auth.Application.UseCases.Users.UpdateUserStatus;
using Module.Auth.Application.UseCases.Users.UpdateUser;
using Module.Auth.Application.UseCases.Users.GetUserDetails;
using Module.Auth.Infrastructure.Authentication;
using Module.Auth.Infrastructure.Branches;
using Module.Auth.Infrastructure.Databases;
using Module.Auth.Infrastructure.Persistence;
using Module.Auth.Infrastructure.Seeder;
using Module.Auth.Application.UseCases.Roles.GetById;
using Module.Auth.Application.UseCases.Roles.Create;
using Module.Auth.Application.UseCases.Roles.GetRoles;
using Module.Auth.Application.UseCases.Users.GeneratePasswordResetToken;
using Module.Auth.Domain.Entities;

namespace Module.Auth;

public static class SharedDependencyInjection
{
    public static IServiceCollection AuthDependencyInjection (this IServiceCollection services, IConfiguration configuration)
    {
        
         services.AddScoped<FeatureUseCases>()
            .AddScoped<CreateFeature>()
            .AddScoped<GetFeature>()
            .AddScoped<ListFeatures>();
         

         services.AddScoped<BranchesUseCases>()
             .AddScoped<CreateBranch>()
             .AddScoped<GetBranches>()
             .AddScoped<UpdateBranch>()
               .AddScoped<ToggleBranchStatus>()
               .AddScoped<GetBranchDetails>()
               .AddScoped<GetBranchTypes>()
               .AddScoped<SetBranchCompleteness>();

         services.AddScoped<RoleUseCases>()
             .AddScoped<GetRoleById>()
             .AddScoped<AddRole>()
             .AddScoped<GetRoles>();
         
        
         
         services.AddScoped<UserUserCases>()
                 .AddScoped<GetAllUsers>()
                 .AddScoped<CreateUser>()
                 .AddScoped<UpdateUserStatus>()
                 .AddScoped<UpdateUser>()
                 .AddScoped<GetUserDetails>()
                 .AddScoped<GeneratePasswordResetToken>();

         // Authentication flow (Identity cookies)
         services.AddScoped<Module.Auth.Application.UseCases.Auth.Login.Login>()
                 .AddScoped<Module.Auth.Application.UseCases.Auth.Logout.Logout>()
                 .AddScoped<Module.Auth.Application.UseCases.Auth.SetupPassword.SetupPassword>()
                 .AddScoped<Module.Auth.Application.UseCases.Auth.SetPasswordByPlatform.SetPasswordByPlatform>();

         services.AddScoped<TenantDatabaseUseCases>()
             .AddScoped<GetTenantDatabases>()
             .AddScoped<GetTenantDatabaseDetails>();

         services.AddScoped<TenantUseCases>()
             .AddScoped<CreateTenant>() ;            

         

         IConfigurationSection authSettingsSection = configuration.GetSection(AuthenticationSettings.SectionName);
         services.Configure<AuthenticationSettings>(authSettingsSection);

         // ── ASP.NET Core Identity (authentication only) ───────────────
         // Cookie schemes live in System.Api (host-level: domain config).
         // Roles of Identity are NOT used: the user-role link is AuthUser.RoleId.
         services.AddIdentityCore<AuthUser>(options =>
         {
             options.Lockout.MaxFailedAccessAttempts = 5;
             options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
             // POS-friendly policy: length + upper + lower + digit. Symbols
             // removed on purpose — staff never remembers them.
             options.Password.RequiredLength = 8;
             options.Password.RequireUppercase = true;
             options.Password.RequireLowercase = true;
             options.Password.RequireDigit = true;
             options.Password.RequireNonAlphanumeric = false;
             options.User.RequireUniqueEmail = true;
         })
             .AddRoles<AuthRole>()
             .AddEntityFrameworkStores<AuthDbContext>()
             .AddSignInManager()
             .AddDefaultTokenProviders();

         services.AddScoped<IUserClaimsPrincipalFactory<AuthUser>, AppClaimsPrincipalFactory>();

         IConfigurationSection projectInfoSection = configuration.GetSection(ProjectInfo.SectionName);
         services.Configure<ProjectInfo>(projectInfoSection);

         services.AddScoped<IAuthDbContext>(sp =>
             sp.GetRequiredService<AuthDbContext>());
         // Infrastructure service registrations
         services.AddScoped<IBranchService, BranchService>();
         //INTEGRATION
          services.AddScoped<IUserIntegrationService, UserIntegrationService>();
          services.AddScoped<ISessionStateService, SessionStateService>();

         services.AddScoped<IDbConnectionTester, DbConnectionTester>();
         services.AddScoped<ITenantDatabaseResolver, TenantDatabaseResolverService>();

         services.AddScoped<IDataSeeder, TenantDataBaseSeeder>()
             .AddScoped<IDataSeeder, FeatureSeeder>()
             .AddScoped<IDataSeeder, PlanSeeder>()
             .AddScoped<IDataSeeder, TenantSeeder>();

        services.AddScoped<ITenantConnectionContext, TenantConnectionContext>();

        services.AddDbContext<AuthDbContext>((sp, options) =>
        {
            var connection = configuration.GetConnectionString("DefaultConnection");
            options.UseNpgsql(connection,
                x => x.MigrationsHistoryTable("__EFMigrationsHistory_shared", null));
        });

         return services;
    }

}
