using Common.Utilities;

namespace Module.Inventory.Application.UseCases.Products.Stats;

public static class ProductStatsErrors
{
    public static readonly Error DateRangeRequired =
        new(ErrorCode.ValidationError, "dateFrom and dateTo are required.");

    public static readonly Error InvalidDateRange =
        new(ErrorCode.ValidationError, "dateTo must be greater than dateFrom.");

    public static readonly Error BranchLookupFailed =
        new(ErrorCode.InternalError, "Failed to resolve branch names.");
}

public record ProductStatsUseCases(GetProductStatsSummary GetSummary, ListProductStatsVariants ListVariants);
