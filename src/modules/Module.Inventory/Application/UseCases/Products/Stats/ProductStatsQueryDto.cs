using System.ComponentModel.DataAnnotations;
using Common.Utilities;
using Module.Inventory.Domain.Products;

namespace Module.Inventory.Application.UseCases.Products.Stats;

/// <summary>
/// Shared filters for both product-stats endpoints.
/// dateFrom/dateTo are UTC instants. When dateTo carries no time component
/// (00:00:00) the whole UTC day is included.
/// </summary>
public class ProductStatsQueryDto : PaginationQueryDto, IValidatableObject
{
    [Required]
    public DateTime? DateFrom { get; set; }

    [Required]
    public DateTime? DateTo { get; set; }

    public Guid? CategoryId { get; set; }
    public Guid? ColorId { get; set; }
    public Guid? SizeId { get; set; }
    public Gender? Gender { get; set; }

    /// <summary>Matches SKU, product, brand, color and size names.</summary>
    public string? Search { get; set; }

    /// <summary>Only variants with stock in the active branch.</summary>
    public bool? WithStock { get; set; }

    /// <summary>Only variants with stock and no sales in the last N days.
    /// The summary always computes DeadVariants with this threshold
    /// (60 days when omitted).</summary>
    public int? SlowMoverDays { get; set; }

    /// <summary>
    /// Only variants that are SELLING and whose stock covers less than N weeks
    /// (replenishment list). Variants without sales are excluded: they never
    /// "run out", they are dead stock instead.
    /// </summary>
    public decimal? MaxWeeksOfCover { get; set; }

    /// <summary>
    /// Include variants of inactive products. Defaults to true: dead stock
    /// frequently lives in products that were deactivated with units left.
    /// </summary>
    public bool? IncludeInactive { get; set; }

    public ProductStatsSortBy SortBy { get; set; } = ProductStatsSortBy.Revenue;
    public bool SortDescending { get; set; } = true;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (DateFrom.HasValue && DateTo.HasValue && DateTo.Value < DateFrom.Value)
            yield return new ValidationResult(
                "dateTo must be greater than or equal to dateFrom",
                [nameof(DateTo)]);
    }
}

/// <summary>
/// Sort keys of the paginated variant table (query: sortBy=Revenue).
/// </summary>
public enum ProductStatsSortBy
{
    Revenue,
    Units,
    Margin,
    Stock,
    StockValue,
    DaysSinceLastSale,
    WeeksOfCover,
    SellThrough,
    Sku,
    ProductName
}
