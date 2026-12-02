using Common.Contracts.authentication;
using Common.Utilities;

namespace Module.Inventory.Application.UseCases.Products.Stats;

/// <summary>
/// Paginated variant table. Cost-gated sort keys fall back to units so the
/// ordering never reveals a value the actor cannot see.
/// </summary>
public class ListProductStatsVariants(ProductStatsReader reader)
{
    private const int MaxPageSize = 200;
    private const int DefaultPageSize = 25;

    public async Task<Result<PagedResultDto<ProductStatsVariantDto>>> Execute(
        ActorContext ctx, ProductStatsQueryDto filter, bool canSeeCost, bool canSeeRevenue)
    {
        var validation = GetProductStatsSummary.Validate(filter);
        if (validation is not null) return validation;

        var rows = await reader.Read(ctx, filter);

        var sortBy = filter.SortBy;
        if (!canSeeCost && sortBy is ProductStatsSortBy.Margin or ProductStatsSortBy.StockValue)
            sortBy = ProductStatsSortBy.Units;
        if (!canSeeRevenue && sortBy == ProductStatsSortBy.Revenue)
            sortBy = ProductStatsSortBy.Units;

        var ordered = Sort(rows, sortBy, filter.SortDescending);

        var page = Math.Max(filter.Page, 1);
        var pageSize = filter.PageSize <= 0 ? DefaultPageSize : Math.Min(filter.PageSize, MaxPageSize);

        var items = ordered
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(r => Map(r, canSeeCost, canSeeRevenue))
            .ToList();

        return new PagedResultDto<ProductStatsVariantDto>
        {
            Items = items,
            TotalCount = rows.Count,
            Page = page,
            PageSize = pageSize
        };
    }

    private static IOrderedEnumerable<ProductStatsRow> Sort(
        List<ProductStatsRow> rows, ProductStatsSortBy sortBy, bool descending)
    {
        IOrderedEnumerable<ProductStatsRow> Apply<TKey>(Func<ProductStatsRow, TKey> keySelector)
            => descending ? rows.OrderByDescending(keySelector) : rows.OrderBy(keySelector);

        var ordered = sortBy switch
        {
            ProductStatsSortBy.Units => Apply(r => r.UnitsSold),
            ProductStatsSortBy.Revenue => Apply(r => r.NetRevenue),
            ProductStatsSortBy.Margin => Apply(r => r.ListPrice - r.AverageCost),
            ProductStatsSortBy.Stock => Apply(r => r.Stock),
            ProductStatsSortBy.StockValue => Apply(r => r.Stock * r.AverageCost),
            ProductStatsSortBy.DaysSinceLastSale => Apply(r => r.DaysSinceLastSale ?? int.MaxValue),
            ProductStatsSortBy.WeeksOfCover => Apply(r => r.WeeksOfCover ?? (descending ? decimal.MinValue : decimal.MaxValue)),
            ProductStatsSortBy.SellThrough => Apply(r => r.SellThroughPct),
            ProductStatsSortBy.Sku => Apply(r => r.Sku),
            ProductStatsSortBy.ProductName => Apply(r => r.ProductName),
            _ => Apply(r => r.NetRevenue)
        };

        return ordered.ThenBy(r => r.Sku);
    }

    private static ProductStatsVariantDto Map(ProductStatsRow r, bool canSeeCost, bool canSeeRevenue)
    {
        var unitMargin = r.ListPrice - r.AverageCost;

        return new ProductStatsVariantDto
        {
            VariantId = r.VariantId,
            ProductId = r.ProductId,
            ProductName = r.ProductName,
            Sku = r.Sku,
            ProductIsActive = r.ProductIsActive,
            CategoryId = r.CategoryId,
            CategoryName = r.CategoryName,
            BrandId = r.BrandId,
            BrandName = r.BrandName,
            ColorId = r.ColorId,
            ColorName = r.ColorName,
            SizeId = r.SizeId,
            SizeName = r.SizeName,
            ListPrice = r.ListPrice,
            AverageCost = canSeeCost ? ProductStatsMath.Round(r.AverageCost) : null,
            UnitMargin = canSeeCost ? ProductStatsMath.Round(unitMargin) : null,
            UnitMarginPct = canSeeCost ? ProductStatsMath.Pct(unitMargin, r.ListPrice) : null,
            UnitsSold = r.UnitsSold,
            UnitsReturned = r.UnitsReturned,
            NetUnits = r.NetUnits,
            NetRevenue = canSeeRevenue ? ProductStatsMath.Round(r.NetRevenue) : null,
            Stock = r.Stock,
            StockValueAtCost = canSeeCost ? ProductStatsMath.Round(r.Stock * r.AverageCost) : null,
            AvgDailyUnits = r.AvgDailyUnits,
            WeeksOfCover = r.WeeksOfCover,
            SellThroughPct = r.SellThroughPct,
            LastSoldAt = r.LastSoldAt,
            DaysSinceLastSale = r.DaysSinceLastSale,
            IsSlowMover = r.IsSlowMover
        };
    }
}
