namespace Module.Inventory.Application.UseCases.Products.Stats;

/// <summary>
/// KPIs and dimension breakdowns over the filtered variant set (not paged).
/// </summary>
public class ProductStatsSummaryDto
{
    public ProductStatsTotalsDto Totals { get; set; } = new();

    /// <summary>
    /// What the actor may see in the current branch scope, resolved server-side.
    /// </summary>
    public ProductStatsCapabilitiesDto Capabilities { get; set; } = new();

    public List<ProductStatsBreakdownDto> ByCategory { get; set; } = [];
    public List<ProductStatsBreakdownDto> ByBrand { get; set; } = [];
    public List<ProductStatsBreakdownDto> BySize { get; set; } = [];

    /// <summary>
    /// One entry per branch in the request scope (zeros when the branch has no
    /// activity). Label is the branch name, Id is the branch id.
    /// </summary>
    public List<ProductStatsBreakdownDto> ByBranch { get; set; } = [];
}

public class ProductStatsCapabilitiesDto
{
    /// <summary>True when the actor has products:cost in every branch of the scope.</summary>
    public bool CanSeeCost { get; set; }

    /// <summary>True when the actor has sales:readAll in every branch of the scope.</summary>
    public bool CanSeeRevenue { get; set; }

    /// <summary>Weeks of cover at or below which a variant is flagged "crit".</summary>
    public decimal CoverCritWeeks { get; set; }

    /// <summary>Weeks of cover at or below which a variant is flagged "warn" (restock target).</summary>
    public decimal CoverOkWeeks { get; set; }
}

public class ProductStatsTotalsDto
{
    /// <summary>Branches included in the request (X-Branch-Id header).</summary>
    public int BranchesInScope { get; set; }

    public int VariantsInScope { get; set; }
    public int UnitsSold { get; set; }
    public int StockUnits { get; set; }
    public decimal SellThroughPct { get; set; }

    // Null when the actor lacks products:cost.
    public decimal? StockAtCost { get; set; }
    public decimal? NominalMarginPct { get; set; }

    // Null when the actor lacks sales:readAll.
    public decimal? NetRevenue { get; set; }
}

public class ProductStatsBreakdownDto
{
    public Guid? Id { get; set; }
    public string Label { get; set; } = string.Empty;
    public int Units { get; set; }
    public int StockUnits { get; set; }

    // Null when the actor lacks sales:readAll.
    public decimal? Revenue { get; set; }

    /// <summary>Share of units over the filtered set (0-100).</summary>
    public decimal SharePct { get; set; }
}
