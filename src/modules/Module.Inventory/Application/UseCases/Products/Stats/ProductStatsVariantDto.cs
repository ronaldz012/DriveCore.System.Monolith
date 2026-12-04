namespace Module.Inventory.Application.UseCases.Products.Stats;

/// <summary>
/// One row of the paginated variant table.
/// </summary>
public class ProductStatsVariantDto
{
    public Guid VariantId { get; set; }
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public bool ProductIsActive { get; set; }

    public Guid CategoryId { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public Guid BrandId { get; set; }
    public string BrandName { get; set; } = string.Empty;
    public Guid ColorId { get; set; }
    public string ColorName { get; set; } = string.Empty;
    public Guid SizeId { get; set; }
    public string SizeName { get; set; } = string.Empty;

    public decimal ListPrice { get; set; }

    // Cost side. Null when the actor lacks products:cost.
    public decimal? AverageCost { get; set; }

    /// <summary>Nominal margin at list price: listPrice - averageCost.</summary>
    public decimal? UnitMargin { get; set; }

    /// <summary>unitMargin / listPrice * 100.</summary>
    public decimal? UnitMarginPct { get; set; }

    public int UnitsSold { get; set; }
    public int UnitsReturned { get; set; }
    public int NetUnits { get; set; }

    // Null when the actor lacks sales:readAll.
    public decimal? NetRevenue { get; set; }

    // Inventory in the branches of the scope.
    public int Stock { get; set; }

    // Null when the actor lacks products:cost.
    public decimal? StockValueAtCost { get; set; }

    public decimal AvgDailyUnits { get; set; }

    /// <summary>Null when the variant had no sales in the window.</summary>
    public decimal? WeeksOfCover { get; set; }

    /// <summary>Cover status; null when there is no stock and no sales.</summary>
    public CoverStatus? CoverStatus { get; set; }

    /// <summary>Projected stock-out date at the window's rhythm (UTC). Null when it never sells.</summary>
    public DateTime? EstimatedRunOutDate { get; set; }

    /// <summary>Units to buy to reach coverOkWeeks. Null when no restock is needed.</summary>
    public int? SuggestedRestockUnits { get; set; }

    public decimal SellThroughPct { get; set; }

    // Aging.
    public DateTime? LastSoldAt { get; set; }
    public int? DaysSinceLastSale { get; set; }
}

/// <summary>Cover status of a variant at the window's sales rhythm.</summary>
public enum CoverStatus
{
    Crit,
    Warn,
    Ok,
    Dead
}
