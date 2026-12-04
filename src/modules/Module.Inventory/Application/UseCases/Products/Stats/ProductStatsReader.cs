using Common.Contracts.authentication;
using Common.Contracts.sales;
using Microsoft.EntityFrameworkCore;
using Module.Inventory.Application.Abstraction;

namespace Module.Inventory.Application.UseCases.Products.Stats;

/// <summary>
/// Intermediate row shared by both stats use cases: catalog fields plus the
/// sales aggregates joined in memory. Money fields are masked per-actor at the
/// DTO mapping stage, never here.
/// </summary>
public sealed class ProductStatsRow
{
    public Guid VariantId { get; init; }
    public Guid ProductId { get; init; }
    public string ProductName { get; init; } = string.Empty;
    public string Sku { get; init; } = string.Empty;
    public bool ProductIsActive { get; init; }

    public Guid CategoryId { get; init; }
    public string CategoryName { get; init; } = string.Empty;
    public Guid BrandId { get; init; }
    public string BrandName { get; init; } = string.Empty;
    public Guid ColorId { get; init; }
    public string ColorName { get; init; } = string.Empty;
    public Guid SizeId { get; init; }
    public string SizeName { get; init; } = string.Empty;
    public int SizeSortOrder { get; init; }
    public string Gender { get; init; } = string.Empty;

    public decimal ListPrice { get; init; }
    public decimal AverageCost { get; init; }

    // Filled from BranchInventories of the requested branches.
    public int Stock { get; set; }
    public Dictionary<Guid, int> StockByBranch { get; } = [];

    // Filled from the sales aggregates.
    public int UnitsSold { get; set; }
    public int UnitsReturned { get; set; }
    public int NetUnits { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal DiscountAmount { get; set; }
    public Dictionary<Guid, VariantSalesAggregateDto> SalesByBranch { get; } = [];

    // Aging.
    public DateTime? LastSoldAt { get; set; }
    public int? DaysSinceLastSale { get; set; }

    // Computed.
    public decimal AvgDailyUnits { get; set; }
    public decimal? WeeksOfCover { get; set; }
    public decimal SellThroughPct { get; set; }

    // Cover / replenishment.
    public CoverStatus? CoverStatus { get; set; }
    public DateTime? EstimatedRunOutDate { get; set; }
    public int? SuggestedRestockUnits { get; set; }
}

/// <summary>
/// Loads the filtered catalog and joins stock + sales aggregates in memory.
/// Shared by the summary and the variants use case so metric rules live once.
/// </summary>
public class ProductStatsReader(IInvDbContext context, IProductSalesStatsService salesStats)
{
    public async Task<List<ProductStatsRow>> Read(ActorContext ctx, ProductStatsQueryDto filter)
    {
        var (fromUtc, toUtc) = ResolveWindow(filter);
        var branchIds = ctx.BranchIds.ToList();

        // ---- Catalog side (SQL filters) ----
        var query = context.ProductVariants.AsNoTracking();

        if (filter.CategoryId is not null)
            query = query.Where(pv => pv.Product.CategoryId == filter.CategoryId);
        if (filter.ColorId is not null)
            query = query.Where(pv => pv.ColorId == filter.ColorId);
        if (filter.SizeId is not null)
            query = query.Where(pv => pv.SizeId == filter.SizeId);
        if (filter.Gender is not null)
            query = query.Where(pv => pv.Product.Gender == filter.Gender);
        if (filter.IncludeInactive != true)
            query = query.Where(pv => pv.Product.IsActive);

        var search = filter.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            foreach (var word in search.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var pattern = $"%{word}%";
                query = query.Where(pv =>
                    EF.Functions.ILike(pv.Sku, pattern) ||
                    EF.Functions.ILike(pv.Product.Name, pattern) ||
                    EF.Functions.ILike(pv.Product.Brand.Name, pattern) ||
                    EF.Functions.ILike(pv.Color.Name, pattern) ||
                    EF.Functions.ILike(pv.Size.Name, pattern));
            }
        }

        var rows = await query
            .Select(pv => new ProductStatsRow
            {
                VariantId = pv.Id,
                ProductId = pv.ProductId,
                ProductName = pv.Product.Name,
                ProductIsActive = pv.Product.IsActive,
                Sku = pv.Sku,
                CategoryId = pv.Product.CategoryId,
                CategoryName = pv.Product.Category.Name,
                BrandId = pv.Product.BrandId,
                BrandName = pv.Product.Brand.Name,
                ColorId = pv.ColorId,
                ColorName = pv.Color.Name,
                SizeId = pv.SizeId,
                SizeName = pv.Size.Name,
                SizeSortOrder = pv.Size.SortOrder,
                Gender = pv.Product.Gender.ToString(),
                ListPrice = pv.Price,
                AverageCost = pv.AverageCost
            })
            .ToListAsync();

        // ---- Stock side: one flat query over the scope branches ----
        var stocks = await context.BranchInventories
            .AsNoTracking()
            .Where(bi => branchIds.Contains(bi.BranchId))
            .Select(bi => new { bi.ProductVariantId, bi.BranchId, bi.Stock })
            .ToListAsync();

        // ---- Sales side: per (branch, variant) aggregates + last sold ----
        var aggregates = await salesStats.GetAggregates(branchIds, fromUtc, toUtc);
        var lastSold = await salesStats.GetLastSoldDates(branchIds);

        var byVariant = rows.ToDictionary(r => r.VariantId);

        foreach (var stock in stocks)
        {
            if (!byVariant.TryGetValue(stock.ProductVariantId, out var row)) continue;
            row.Stock += stock.Stock;
            row.StockByBranch[stock.BranchId] = row.StockByBranch.GetValueOrDefault(stock.BranchId) + stock.Stock;
        }

        foreach (var agg in aggregates)
        {
            if (!byVariant.TryGetValue(agg.VariantId, out var row)) continue;
            row.UnitsSold += agg.UnitsSold;
            row.UnitsReturned += agg.UnitsReturned;
            row.NetUnits += agg.NetUnits;
            row.NetRevenue += agg.NetRevenue;
            row.DiscountAmount += agg.DiscountAmount;
            row.SalesByBranch[agg.BranchId] = agg;
        }

        // ---- Metrics ----
        var windowDays = Math.Max((toUtc - fromUtc).TotalDays, 1);
        var now = DateTime.UtcNow;
        var critWeeks = filter.CoverCritWeeks;
        var okWeeks = filter.CoverOkWeeks;

        foreach (var row in rows)
        {
            if (lastSold.TryGetValue(row.VariantId, out var last))
            {
                row.LastSoldAt = last;
                row.DaysSinceLastSale = Math.Max(0, (int)Math.Floor((now - last).TotalDays));
            }

            var salesUnits = Math.Max(row.NetUnits, 0);
            row.AvgDailyUnits = Math.Round(salesUnits / (decimal)windowDays, 4);
            row.WeeksOfCover = row.AvgDailyUnits > 0
                ? Math.Round(row.Stock / (row.AvgDailyUnits * 7), 2)
                : null;

            var denominator = salesUnits + row.Stock;
            row.SellThroughPct = denominator > 0
                ? Math.Round((decimal)salesUnits / denominator * 100, 2)
                : 0;

            // Cover is a projection from today at the window's sales rhythm.
            row.CoverStatus = ResolveCoverStatus(row.Stock, row.WeeksOfCover, critWeeks, okWeeks);
            row.EstimatedRunOutDate = row.WeeksOfCover is null
                ? null
                : now.Date.AddDays((int)Math.Ceiling(row.WeeksOfCover.Value * 7m));
            row.SuggestedRestockUnits = row.CoverStatus is CoverStatus.Crit or CoverStatus.Warn
                ? Math.Max(0, (int)Math.Ceiling(row.AvgDailyUnits * okWeeks * 7m) - row.Stock)
                : null;
        }

        // ---- Metric filters (computed values, applied in memory) ----
        IEnumerable<ProductStatsRow> filtered = rows;
        if (filter.WithStock == true)
            filtered = filtered.Where(r => r.Stock > 0);
        if (filter.MaxNetUnits is not null)
            filtered = filtered.Where(r => r.NetUnits <= filter.MaxNetUnits.Value);
        if (filter.MaxWeeksOfCover is not null)
        {
            // Replenishment filter: only variants that are actually selling.
            // Dead stock has no cover (null) and must stay out of this list.
            var maxCover = filter.MaxWeeksOfCover.Value;
            filtered = filtered.Where(r => r.WeeksOfCover is not null && r.WeeksOfCover <= maxCover);
        }

        return filtered.ToList();
    }

    private static CoverStatus? ResolveCoverStatus(
        int stock, decimal? weeksOfCover, decimal critWeeks, decimal okWeeks)
    {
        if (weeksOfCover is null)
            return stock > 0 ? CoverStatus.Dead : null;

        if (weeksOfCover <= critWeeks) return CoverStatus.Crit;
        if (weeksOfCover <= okWeeks) return CoverStatus.Warn;
        return CoverStatus.Ok;
    }

    private static (DateTime fromUtc, DateTime toUtc) ResolveWindow(ProductStatsQueryDto filter)
    {
        var from = filter.DateFrom!.Value;
        var to = filter.DateTo!.Value;

        // A date-only upper bound means "include the whole day".
        if (to.TimeOfDay == TimeSpan.Zero)
            to = to.AddDays(1);

        return (
            DateTime.SpecifyKind(from, DateTimeKind.Utc),
            DateTime.SpecifyKind(to, DateTimeKind.Utc));
    }
}

/// <summary>Shared rounding/percentage helpers for the stats use cases.</summary>
public static class ProductStatsMath
{
    public static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal Pct(decimal numerator, decimal denominator)
        => denominator == 0 ? 0 : Round(numerator / denominator * 100);
}
