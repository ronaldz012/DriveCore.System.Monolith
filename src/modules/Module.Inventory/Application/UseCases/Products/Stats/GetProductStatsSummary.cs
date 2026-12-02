using Common.Contracts.authentication;
using Common.Contracts.branches;
using Common.Utilities;
using Microsoft.EntityFrameworkCore;

namespace Module.Inventory.Application.UseCases.Products.Stats;

/// <summary>
/// KPIs and dimension breakdowns over the filtered variant set. Cost fields
/// require products:cost, revenue fields require sales:readAll; both arrive as
/// booleans from the controller.
/// </summary>
public class GetProductStatsSummary(ProductStatsReader reader, IBranchService branchService)
{
    public async Task<Result<ProductStatsSummaryDto>> Execute(
        ActorContext ctx, ProductStatsQueryDto filter, bool canSeeCost, bool canSeeRevenue)
    {
        var validation = Validate(filter);
        if (validation is not null) return validation;

        var rows = await reader.Read(ctx, filter);

        var branchesResult = await branchService.GetBranchesByIds(ctx.BranchIds.ToList());
        if (!branchesResult.IsSuccess)
            return ProductStatsErrors.BranchLookupFailed;

        var branchNames = branchesResult.Value.ToDictionary(b => b.Id, b => b.Name);

        var unitsSold = rows.Sum(r => r.UnitsSold);
        var stockUnits = rows.Sum(r => r.Stock);
        var salesUnits = rows.Sum(r => Math.Max(r.NetUnits, 0));

        var listValue = rows.Sum(r => r.UnitsSold * r.ListPrice);
        var nominalMarginValue = rows.Sum(r => r.UnitsSold * (r.ListPrice - r.AverageCost));

        var summary = new ProductStatsSummaryDto
        {
            Totals = new ProductStatsTotalsDto
            {
                BranchesInScope = ctx.BranchIds.Count,
                VariantsInScope = rows.Count,
                DeadVariants = rows.Count(r => r.IsSlowMover),
                UnitsSold = unitsSold,
                StockUnits = stockUnits,
                SellThroughPct = ProductStatsMath.Pct(salesUnits, salesUnits + stockUnits),
                StockAtCost = canSeeCost ? ProductStatsMath.Round(rows.Sum(r => r.Stock * r.AverageCost)) : null,
                NominalMarginPct = canSeeCost ? ProductStatsMath.Pct(nominalMarginValue, listValue) : null,
                NetRevenue = canSeeRevenue ? ProductStatsMath.Round(rows.Sum(r => r.NetRevenue)) : null
            },
            Capabilities = new ProductStatsCapabilitiesDto
            {
                CanSeeCost = canSeeCost,
                CanSeeRevenue = canSeeRevenue
            },
            ByCategory = BuildBreakdown(rows, r => (r.CategoryId, r.CategoryName, 0), canSeeRevenue, sequentialOrder: false),
            ByBrand = BuildBreakdown(rows, r => (r.BrandId, r.BrandName, 0), canSeeRevenue, sequentialOrder: false),
            BySize = BuildBreakdown(rows, r => (r.SizeId, r.SizeName, r.SizeSortOrder), canSeeRevenue, sequentialOrder: true),
            ByBranch = BuildByBranch(rows, ctx.BranchIds, branchNames, canSeeRevenue)
        };

        return summary;
    }

    internal static Error? Validate(ProductStatsQueryDto filter)
    {
        if (filter.DateFrom is null || filter.DateTo is null)
            return ProductStatsErrors.DateRangeRequired;

        if (filter.DateTo.Value < filter.DateFrom.Value)
            return ProductStatsErrors.InvalidDateRange;

        return null;
    }

    private static List<ProductStatsBreakdownDto> BuildBreakdown(
        List<ProductStatsRow> rows,
        Func<ProductStatsRow, (Guid? Id, string Label, int Order)> keySelector,
        bool canSeeRevenue,
        bool sequentialOrder)
    {
        var groups = rows
            .GroupBy(keySelector)
            .Select(g => new
            {
                Order = g.Key.Order,
                Dto = new ProductStatsBreakdownDto
                {
                    Id = g.Key.Id,
                    Label = g.Key.Label,
                    Units = g.Sum(r => r.UnitsSold),
                    StockUnits = g.Sum(r => r.Stock),
                    Revenue = canSeeRevenue ? ProductStatsMath.Round(g.Sum(r => r.NetRevenue)) : null
                }
            })
            .ToList();

        var ordered = sequentialOrder
            ? groups.OrderBy(g => g.Order).ThenBy(g => g.Dto.Label)
            : groups.OrderByDescending(g => g.Dto.Units).ThenBy(g => g.Dto.Label);

        var result = ordered.Select(g => g.Dto).ToList();

        var totalUnits = result.Sum(x => x.Units);
        foreach (var entry in result)
            entry.SharePct = ProductStatsMath.Pct(entry.Units, totalUnits);

        return result;
    }

    private static List<ProductStatsBreakdownDto> BuildByBranch(
        List<ProductStatsRow> rows,
        IReadOnlyList<Guid> branchIds,
        Dictionary<Guid, string> branchNames,
        bool canSeeRevenue)
    {
        var result = branchIds.Select(bid => new ProductStatsBreakdownDto
        {
            Id = bid,
            Label = branchNames.GetValueOrDefault(bid) ?? "Unknown",
            Units = rows.Sum(r => r.SalesByBranch.TryGetValue(bid, out var a) ? a.UnitsSold : 0),
            StockUnits = rows.Sum(r => r.StockByBranch.GetValueOrDefault(bid)),
            Revenue = canSeeRevenue
                ? ProductStatsMath.Round(rows.Sum(r => r.SalesByBranch.TryGetValue(bid, out var a) ? a.NetRevenue : 0))
                : null
        }).ToList();

        var totalUnits = result.Sum(x => x.Units);
        foreach (var entry in result)
            entry.SharePct = ProductStatsMath.Pct(entry.Units, totalUnits);

        return result;
    }
}
