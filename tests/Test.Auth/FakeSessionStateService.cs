using Common.Contracts.authentication;
using Common.Contracts.authentication.dtos;
using Common.Utilities;
using Module.Auth.Application.Abstraction;

namespace Test.Auth;

// No-op session for use cases that only interact with cache invalidation.
public class FakeSessionStateService : ISessionStateService
{
    public int InvalidateUserCalls;

    public Task<Result<AuthenticatedSessionDto>> AuthenticateByExternalIdAsync(string externalAuthId)
        => Task.FromResult<Result<AuthenticatedSessionDto>>(
            new Error(ErrorCode.Unauthorized, "No session in tests"));

    public Result<SessionStateDto> GetSessionAsync()
        => new Error(ErrorCode.Unauthorized, "No session in tests");

    public Result<ActorContext> GetActorContext()
        => new Error(ErrorCode.Unauthorized, "No session in tests");

    public Result<bool> HasPermission(string feature, string permission) => false;

    public void Invalidate(string externalAuthId) { }

    public void InvalidateUser(Guid userId) => InvalidateUserCalls++;

    public void InvalidateTenant(Guid tenantId) { }
}
