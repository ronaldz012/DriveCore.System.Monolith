using Common.Contracts.sales;
using Microsoft.EntityFrameworkCore;
using Module.Sales.Application.Abstraction;
using Module.Sales.Domain;

namespace Module.Sales.Infrastructure;

/// <summary>
/// Read model for the Inventory module's product statistics. Aggregates sale
/// lines per (branch, variant) so the consumer can consolidate the scope or
/// split it by branch without extra queries.
/// </summary>
public class ProductSalesStatsService(ISalesDbContext context) : IProductSalesStatsService
{
    public async Task<List<VariantSalesAggregateDto>> GetAggregates(
        IReadOnlyCollection<Guid> branchIds, DateTime fromUtc, DateTime toUtc)
    {
        return await context.SaleItems
            .AsNoTracking()
            .Where(si => si.ProductVariantId != null
                      && branchIds.Contains(si.Sale.BranchId)
                      && si.Sale.CreatedAt >= fromUtc
                      && si.Sale.CreatedAt < toUtc)
            .GroupBy(si => new { si.Sale.BranchId, VariantId = si.ProductVariantId!.Value })
            .Select(g => new VariantSalesAggregateDto(
                g.Key.BranchId,
                g.Key.VariantId,
                g.Sum(x => x.Quantity > 0 ? x.Quantity : 0),
                g.Sum(x => x.Quantity < 0 ? -x.Quantity : 0),
                g.Sum(x => x.Quantity),
                g.Sum(x => x.FinalPrice),
                g.Sum(x => x.DiscountAmount * x.Quantity)))
            .ToListAsync();
    }

    public async Task<Dictionary<Guid, DateTime>> GetLastSoldDates(IReadOnlyCollection<Guid> branchIds)
    {
        var rows = await context.SaleItems
            .AsNoTracking()
            .Where(si => si.ProductVariantId != null
                      && si.Quantity > 0
                      && branchIds.Contains(si.Sale.BranchId)
                      && si.Sale.Type == SaleType.Sale)
            .GroupBy(si => si.ProductVariantId!.Value)
            .Select(g => new { VariantId = g.Key, LastSoldAt = g.Max(x => x.Sale.CreatedAt) })
            .ToListAsync();

        return rows.ToDictionary(x => x.VariantId, x => x.LastSoldAt);
    }
}
