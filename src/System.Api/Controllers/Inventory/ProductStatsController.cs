using System.Api.Attributes;
using System.Api.Result;
using Common.Contracts.authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Module.Auth.Application.Abstraction;
using Module.Inventory.Application.UseCases.Products.Stats;

namespace System.Api.Controllers.Inventory;

[Route("api/Product/stats")]
[ApiController]
[Tags("Inventory | Product Stats")]
[Authorize]
public class ProductStatsController(ProductStatsUseCases useCases, ISessionStateService currentUser) : ControllerBase
{
    [HttpGet("summary")]
    [RequireFeature("products", "stats", true)]
    public async Task<IActionResult> GetSummary([FromQuery] ProductStatsQueryDto query)
    {
        var actorResult = currentUser.GetActorContext();
        if (!actorResult.IsSuccess) return actorResult.ToValueOrProblemDetails();

        var costResult = currentUser.HasPermission("products", "cost");
        var revenueResult = currentUser.HasPermission("sales", "readAll");

        var canSeeCost = costResult.IsSuccess && costResult.Value;
        var canSeeRevenue = revenueResult.IsSuccess && revenueResult.Value;

        return await useCases.GetSummary
            .Execute(actorResult.Value, query, canSeeCost, canSeeRevenue)
            .ToValueOrProblemDetails();
    }

    [HttpGet("variants")]
    [RequireFeature("products", "stats", true)]
    public async Task<IActionResult> GetVariants([FromQuery] ProductStatsQueryDto query)
    {
        var actorResult = currentUser.GetActorContext();
        if (!actorResult.IsSuccess) return actorResult.ToValueOrProblemDetails();

        var costResult = currentUser.HasPermission("products", "cost");
        var revenueResult = currentUser.HasPermission("sales", "readAll");

        var canSeeCost = costResult.IsSuccess && costResult.Value;
        var canSeeRevenue = revenueResult.IsSuccess && revenueResult.Value;

        return await useCases.ListVariants
            .Execute(actorResult.Value, query, canSeeCost, canSeeRevenue)
            .ToValueOrProblemDetails();
    }
}
