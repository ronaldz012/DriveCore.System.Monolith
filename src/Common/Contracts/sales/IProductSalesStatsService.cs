namespace Common.Contracts.sales;

/// <summary>
/// Read model consumed by the Inventory module to build product statistics.
/// Implemented by Module.Sales, which owns the sale transactions.
/// </summary>
public interface IProductSalesStatsService
{
    /// <summary>
    /// Aggregates the sale lines of every variant for the given branches and window.
    /// One row per (branch, variant) so callers can both consolidate and split.
    /// Returns are already netted by the domain (negative quantity / FinalPrice).
    /// </summary>
    Task<List<VariantSalesAggregateDto>> GetAggregates(
        IReadOnlyCollection<Guid> branchIds, DateTime fromUtc, DateTime toUtc);

    /// <summary>
    /// Last sale date per variant across the given branches (all time, sales only —
    /// returns are ignored). Variants without sales are absent from the dictionary.
    /// </summary>
    Task<Dictionary<Guid, DateTime>> GetLastSoldDates(IReadOnlyCollection<Guid> branchIds);
}

/// <summary>
/// Aggregates of one variant's sale lines for one branch and window.
/// </summary>
public record VariantSalesAggregateDto(
    Guid BranchId,
    Guid VariantId,
    int UnitsSold,
    int UnitsReturned,
    int NetUnits,
    decimal NetRevenue,
    decimal DiscountAmount);
