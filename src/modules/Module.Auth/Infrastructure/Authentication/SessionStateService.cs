using Common.Contracts.authentication;
using Common.Contracts.authentication.dtos;
using Common.Utilities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Module.Auth.Application.Abstraction;
using Module.Auth.Domain;

namespace Module.Auth.Infrastructure.Authentication;

public class SessionStateService(
    IMemoryCache cache,
    IAuthDbContext context,
    IHttpContextAccessor httpContextAccessor) : ISessionStateService
{
    private AuthenticatedSessionDto? _session;

    private static readonly MemoryCacheEntryOptions CacheOpts =
        new MemoryCacheEntryOptions().SetAbsoluteExpiration(TimeSpan.FromMinutes(30));

    private static string Key(string externalAuthId) => $"session_state:{externalAuthId}";
    private static string UserKey(Guid userId) => $"session_state:user:{userId}";

    public async Task<Result<AuthenticatedSessionDto>> AuthenticateByExternalIdAsync(string externalAuthId)
    {
        // Cached (shared across requests)? Hydrate _session and return.
        if (cache.TryGetValue(Key(externalAuthId), out AuthenticatedSessionDto? cached) && cached is not null)
        {
            _session = cached;
            return cached;
        }

        // Slice 2a: authentication still resolves through the legacy Users row
        // (Auth0 linkage lives there). Authorization — roles, permissions and
        // branch access — is already resolved from the new Identity tables.
        var user = await context.Users
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.ExternalAuthId == externalAuthId);

        if (user is null)
            return new Error(ErrorCode.NotFound, "No user is linked to this external account");

        if (!user.IsActive)
            return new Error(ErrorCode.Unauthorized, "User account is inactive");

        var tenant = await context.Tenants
            .IgnoreQueryFilters()
            .Include(t => t.Plan)
            .Include(t => t.TenantDataBase)
            .Include(t => t.Branches)
            .FirstAsync(t => t.Id == user.TenantId);

        var session = await BuildAsync(user, tenant);

        var authenticatedSession = new AuthenticatedSessionDto
        {
            Session = session,
            Schema = tenant.TenantDataBase.Schema,
            DatabaseName = tenant.TenantDataBase.Name,
            ExternalAuthId = externalAuthId
        };

        // Dual key: by external id (this lookup) and by user id (so admin
        // use cases can invalidate a session they only know by user id).
        cache.Set(Key(externalAuthId), authenticatedSession, CacheOpts);
        cache.Set(UserKey(user.Id), authenticatedSession, CacheOpts);

        _session = authenticatedSession;

        return authenticatedSession;
    }

    public Result<SessionStateDto> GetSessionAsync()
    {
        if (_session is null)
            return new Error(ErrorCode.Unauthorized, "Session is not hydrated");

        return _session.Session;
    }

    public Result<ActorContext> GetActorContext()
    {
        if (_session is null)
            return new Error(ErrorCode.Unauthorized, "Session is not hydrated");

        var user = _session.Session.User;
        var branchIds = ResolveRequestedBranchIds();

        var actor = new ActorContext(
            user.TenantId,
            user.Id,
            $"{user.FirstName} {user.LastName}".Trim(),
            branchIds.FirstOrDefault(),
            branchIds);

        return actor;
    }

    public Result<bool> HasPermission(string feature, string permission)
    {
        if (_session is null)
            return new Error(ErrorCode.Unauthorized, "Session is not hydrated");

        var session = _session.Session;

        // Tenant-wide permissions (users/roles/branches/tenants) are not tied
        // to a branch — a single claim lookup decides them.
        if (session.TenantWidePermissions.Contains($"{feature}.{permission}"))
            return true;

        var branchIds = ResolveRequestedBranchIds();
        if (branchIds.Count == 0)
            return new Error(ErrorCode.BadRequest, "No se especificó ninguna sucursal.");

        foreach (var branchId in branchIds)
        {
            var branch = session.Branches.FirstOrDefault(b => b.BranchId == branchId);
            if (branch is null)
                return new Error(ErrorCode.Forbidden, "Acceso denegado a una o más sucursales solicitadas.");

            var allowed = branch.Features.Any(f =>
                f.Key == feature &&
                f.Permissions.Contains(permission));

            if (!allowed)
                return false;
        }

        return true;
    }

    private List<Guid> ResolveRequestedBranchIds()
    {
        var branchHeader = httpContextAccessor.HttpContext?.Request.Headers["X-Branch-Id"].ToString();

        if (string.IsNullOrWhiteSpace(branchHeader))
            return [];

        return branchHeader.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Guid.TryParse(s.Trim(), out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .ToList();
    }

    public void Invalidate(string externalAuthId)
    {
        cache.Remove(Key(externalAuthId));
        _session = null;
    }

    public void InvalidateUser(Guid userId)
    {
        cache.Remove(UserKey(userId));
        _session = null;
    }

    public void InvalidateTenant(Guid tenantId)
    {
        _session = null;
    }

    private async Task<SessionStateDto> BuildAsync(User user, Tenant tenant)
    {
        var userDetail = new UserDetailResponse
        {
            Id = user.Id,
            Username = user.Username,
            Email = user.Email,
            IsAdmin = user.IsAdmin,
            UserType = (int)user.Type,
            FirstName = user.FirstName,
            LastName = user.LastName,
            TenantId = user.TenantId,
            IsActive = user.IsActive,
        };

        // One authorization path for everyone: the role's claims. Owners and
        // administrators pass because their roles carry the full claim set,
        // not because of a bypass.
        var authUser = await context.AuthUsers
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == user.Id);

        List<string> claims = [];
        string roleName = string.Empty;

        if (authUser is not null)
        {
            roleName = await context.AuthRoles
                .IgnoreQueryFilters()
                .Where(r => r.Id == authUser.RoleId)
                .Select(r => r.Name)
                .FirstOrDefaultAsync() ?? string.Empty;

            claims = await context.RoleClaims
                .IgnoreQueryFilters()
                .Where(rc => rc.RoleId == authUser.RoleId && rc.ClaimType == "permission")
                .Select(rc => rc.ClaimValue!)
                .ToListAsync();
        }

        // Feature metadata for the business claims (the feature key is the
        // part of the claim before the dot).
        var businessFeatureKeys = claims
            .Select(c => c.Split('.')[0])
            .Distinct()
            .ToList();

        var features = await context.Features
            .Where(f => businessFeatureKeys.Contains(f.Key))
            .ToDictionaryAsync(f => f.Key);

        // Tenant-wide claims are those whose feature key has no Feature row
        // (users/roles/branches/tenants — administration, not business).
        var tenantWide = claims
            .Where(c => !features.ContainsKey(c.Split('.')[0]))
            .ToList();

        var branches = await context.UserBranches
            .IgnoreQueryFilters()
            .Where(ub => ub.UserId == user.Id && ub.DeletedAt == null)
            .Select(ub => new
            {
                ub.BranchId,
                BranchName = ub.Branch.Name,
                AllowedFeatureKeys = ub.Branch.AllowedFeatureKeys
            })
            .ToListAsync();

        var branchDtos = branches.Select(b =>
        {
            // Claims of this branch's features, action part only — the Me
            // contract keeps the pre-2a shape ("read", "create", ...).
            var featureDtos = claims
                .Where(c => features.ContainsKey(c.Split('.')[0]))
                .Where(c => b.AllowedFeatureKeys.Contains(c.Split('.')[0]))
                .GroupBy(c => c.Split('.')[0])
                .Select(g =>
                {
                    var f = features[g.Key];
                    return new SessionFeatureDto
                    {
                        Key = f.Key,
                        DisplayName = f.DisplayName,
                        Route = f.Route,
                        Icon = f.Icon,
                        Module = f.Module.ToString().ToLower(),
                        IsMenu = f.IsMenu,
                        Permissions = g.Select(c => c.Split('.')[1]).ToList()
                    };
                })
                .OrderBy(f => f.Module)
                .ToList();

            return new PermissionsByBranchDto
            {
                BranchId = b.BranchId,
                BranchName = b.BranchName,
                Role = roleName,
                Features = featureDtos
            };
        }).ToList();

        var activeUsers = await context.AuthUsers.IgnoreQueryFilters()
            .CountAsync(u => u.TenantId == tenant.Id && u.IsActive);

        var activeBranches = await context.Branches.IgnoreQueryFilters()
            .CountAsync(b => b.TenantId == tenant.Id && b.IsActive);

        var tenantPlan = new TenantPlanUsageDto(
            tenant.Plan.Name,
            tenant.Plan.AllowedFeatureKeys,
            tenant.Plan.MaxUsers,
            activeUsers,
            tenant.Plan.MaxBranches,
            activeBranches
        );

        return new SessionStateDto(userDetail, branchDtos, tenantPlan, tenantWide);
    }
}
