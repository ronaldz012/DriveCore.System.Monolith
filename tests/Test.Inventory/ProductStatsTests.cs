using Common.Contracts.authentication;
using Common.Contracts.branches;
using Common.Contracts.branches.dtos;
using Common.Contracts.sales;
using Module.Inventory.Application.UseCases.Products.Stats;
using Module.Inventory.Domain.Inventory;
using Module.Inventory.Domain.Products;
using Moq;
using System.Infrastructure.Persistence;

namespace Test.Inventory;

public class ProductStatsTests
{
    private static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid BranchA = Guid.NewGuid();
    private static readonly Guid BranchB = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly DateTime Day = new(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);

    private static ActorContext ActorBoth() => new(TenantId, UserId, "Test User", BranchA, [BranchA, BranchB]);
    private static ActorContext ActorA() => new(TenantId, UserId, "Test User", BranchA, [BranchA]);

    private static AppDbContext CreateDbContext()
    {
        var tenantCtx = TestInvDbContextFactory.CreateTenantContext(TenantId);
        return TestInvDbContextFactory.Create(tenantCtx);
    }

    private static IBranchService CreateBranchServiceMock()
    {
        var mock = new Mock<IBranchService>();
        mock.Setup(s => s.GetBranchesByIds(It.IsAny<List<Guid>>()))
            .ReturnsAsync((List<Guid> ids) => ids.Select(id => new BranchDto
            {
                Id = id,
                Name = id == BranchA ? "Sucursal A" : "Sucursal B",
                BranchCode = "Loc",
                Status = true
            }).ToList());
        return mock.Object;
    }

    private sealed class FakeProductSalesStats : IProductSalesStatsService
    {
        public List<VariantSalesAggregateDto> Aggregates { get; set; } = [];
        public Dictionary<Guid, DateTime> LastSold { get; set; } = [];

        public Task<List<VariantSalesAggregateDto>> GetAggregates(
            IReadOnlyCollection<Guid> branchIds, DateTime fromUtc, DateTime toUtc)
            => Task.FromResult(Aggregates.Where(a => branchIds.Contains(a.BranchId)).ToList());

        public Task<Dictionary<Guid, DateTime>> GetLastSoldDates(IReadOnlyCollection<Guid> branchIds)
            => Task.FromResult(LastSold);
    }

    /// <summary>
    /// Four variants of one product:
    /// V1 — price 45 / cost 18, 22 units in A, sold 4 in the window (revenue 180).
    /// V2 — price 30 / cost 20, no stock, never sold.
    /// V3 — price 50 / cost 25, 10 units in B, never sold (dead).
    /// V4 — price 40 / cost 10, 5 units in A, last sold 90 days ago (dead).
    /// </summary>
    private sealed class Catalog
    {
        public Guid V1 { get; init; }
        public Guid V2 { get; init; }
        public Guid V3 { get; init; }
        public Guid V4 { get; init; }
        public Guid ProductId { get; init; }
    }

    private static async Task<Catalog> SeedCatalog(AppDbContext ctx)
    {
        var brand = new Brand { Id = Guid.NewGuid(), Name = "Blumer", Prefix = "BLU", TenantId = TenantId, CreatedBy = UserId, CreatedByName = "Test" };
        var category = new Category { Id = Guid.NewGuid(), Name = "Camisas", TenantId = TenantId, CreatedBy = UserId, CreatedByName = "Test" };
        var color = new Color { Id = Guid.NewGuid(), Name = "Negro", TenantId = TenantId, CreatedBy = UserId, CreatedByName = "Test" };
        var size38 = new Size { Id = Guid.NewGuid(), Name = "38", SortOrder = 1, TenantId = TenantId, CreatedBy = UserId, CreatedByName = "Test" };
        var size40 = new Size { Id = Guid.NewGuid(), Name = "40", SortOrder = 2, TenantId = TenantId, CreatedBy = UserId, CreatedByName = "Test" };
        ctx.Brands.Add(brand);
        ctx.Categories.Add(category);
        ctx.Colors.Add(color);
        ctx.Sizes.AddRange(size38, size40);
        await ctx.SaveChangesAsync();

        var product = new Product
        {
            Id = Guid.NewGuid(),
            TenantId = TenantId,
            Name = "Camisa Oxford",
            BrandId = brand.Id,
            CategoryId = category.Id,
            IsActive = true,
            CreatedBy = UserId,
            CreatedByName = "Test"
        };
        ctx.Products.Add(product);
        await ctx.SaveChangesAsync();

        var v1 = new ProductVariant { Id = Guid.NewGuid(), TenantId = TenantId, ProductId = product.Id, Sku = "V1", ColorId = color.Id, SizeId = size38.Id, Price = 45m, AverageCost = 18m, CreatedBy = UserId, CreatedByName = "Test" };
        var v2 = new ProductVariant { Id = Guid.NewGuid(), TenantId = TenantId, ProductId = product.Id, Sku = "V2", ColorId = color.Id, SizeId = size40.Id, Price = 30m, AverageCost = 20m, CreatedBy = UserId, CreatedByName = "Test" };
        var v3 = new ProductVariant { Id = Guid.NewGuid(), TenantId = TenantId, ProductId = product.Id, Sku = "V3", ColorId = color.Id, SizeId = size38.Id, Price = 50m, AverageCost = 25m, CreatedBy = UserId, CreatedByName = "Test" };
        var v4 = new ProductVariant { Id = Guid.NewGuid(), TenantId = TenantId, ProductId = product.Id, Sku = "V4", ColorId = color.Id, SizeId = size40.Id, Price = 40m, AverageCost = 10m, CreatedBy = UserId, CreatedByName = "Test" };
        ctx.ProductVariants.AddRange(v1, v2, v3, v4);
        await ctx.SaveChangesAsync();

        ctx.BranchInventories.AddRange(
            new BranchInventory { ProductVariantId = v1.Id, BranchId = BranchA, Stock = 22, CreatedBy = UserId, CreatedByName = "Test" },
            new BranchInventory { ProductVariantId = v3.Id, BranchId = BranchB, Stock = 10, CreatedBy = UserId, CreatedByName = "Test" },
            new BranchInventory { ProductVariantId = v4.Id, BranchId = BranchA, Stock = 5, CreatedBy = UserId, CreatedByName = "Test" });
        await ctx.SaveChangesAsync();

        return new Catalog { V1 = v1.Id, V2 = v2.Id, V3 = v3.Id, V4 = v4.Id, ProductId = product.Id };
    }

    private static FakeProductSalesStats CreateSales(Catalog catalog)
    {
        return new FakeProductSalesStats
        {
            Aggregates =
            [
                new VariantSalesAggregateDto(BranchA, catalog.V1, 4, 0, 4, 180m, 0m)
            ],
            LastSold = new Dictionary<Guid, DateTime>
            {
                [catalog.V1] = DateTime.UtcNow,
                [catalog.V4] = DateTime.UtcNow.AddDays(-90)
            }
        };
    }

    private static ProductStatsQueryDto Query() => new()
    {
        DateFrom = Day,
        DateTo = Day.AddDays(30)
    };

    // ------------------------------------------------------------------ Summary

    [Fact]
    public async Task Summary_ShouldComputeTotals_OverTheWholeScope()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);

        var sut = new GetProductStatsSummary(new ProductStatsReader(ctx, CreateSales(catalog)), CreateBranchServiceMock());

        var result = await sut.Execute(ActorBoth(), Query(), canSeeCost: true, canSeeRevenue: true);

        Assert.True(result.IsSuccess, result.Error?.Message);
        var totals = result.Value!.Totals;

        Assert.Equal(2, totals.BranchesInScope);
        Assert.Equal(4, totals.VariantsInScope);
        Assert.Equal(2, totals.DeadVariants);           // V3 (never sold) + V4 (90 days)
        Assert.Equal(4, totals.UnitsSold);
        Assert.Equal(37, totals.StockUnits);            // 22 + 10 + 5
        Assert.Equal(696m, totals.StockAtCost);         // 22*18 + 10*25 + 5*10
        Assert.Equal(60m, totals.NominalMarginPct);     // 4*(45-18) / 4*45
        Assert.Equal(180m, totals.NetRevenue);
        Assert.True(result.Value.Capabilities.CanSeeCost);
        Assert.True(result.Value.Capabilities.CanSeeRevenue);
    }

    [Fact]
    public async Task Summary_ShouldMaskMoney_WhenPermissionsMissing()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);

        var sut = new GetProductStatsSummary(new ProductStatsReader(ctx, CreateSales(catalog)), CreateBranchServiceMock());

        var result = await sut.Execute(ActorBoth(), Query(), canSeeCost: false, canSeeRevenue: false);

        Assert.True(result.IsSuccess);
        var totals = result.Value!.Totals;

        Assert.Null(totals.StockAtCost);
        Assert.Null(totals.NominalMarginPct);
        Assert.Null(totals.NetRevenue);

        // Operational data stays visible.
        Assert.Equal(4, totals.UnitsSold);
        Assert.Equal(37, totals.StockUnits);
        Assert.Equal(2, totals.DeadVariants);

        Assert.False(result.Value.Capabilities.CanSeeCost);
        Assert.False(result.Value.Capabilities.CanSeeRevenue);
        Assert.Null(result.Value.ByCategory.Single().Revenue);
    }

    [Fact]
    public async Task Summary_ShouldSplitByBranch_WithOneEntryPerScopeBranch()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);

        var sut = new GetProductStatsSummary(new ProductStatsReader(ctx, CreateSales(catalog)), CreateBranchServiceMock());

        var result = await sut.Execute(ActorBoth(), Query(), canSeeCost: true, canSeeRevenue: true);

        Assert.True(result.IsSuccess);
        var byBranch = result.Value!.ByBranch;

        Assert.Equal(2, byBranch.Count);
        var a = byBranch.Single(b => b.Id == BranchA);
        var b = byBranch.Single(b => b.Id == BranchB);
        Assert.Equal(4, a.Units);
        Assert.Equal(27, a.StockUnits);                 // 22 + 5
        Assert.Equal(180m, a.Revenue);
        Assert.Equal(0, b.Units);
        Assert.Equal(10, b.StockUnits);
        Assert.Equal(0m, b.Revenue);
        Assert.Equal("Sucursal B", b.Label);
    }

    [Fact]
    public async Task Summary_ShouldOrderSizesBySortOrder()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);

        var sut = new GetProductStatsSummary(new ProductStatsReader(ctx, CreateSales(catalog)), CreateBranchServiceMock());

        var result = await sut.Execute(ActorBoth(), Query(), canSeeCost: true, canSeeRevenue: true);

        Assert.True(result.IsSuccess);
        var bySize = result.Value!.BySize;

        Assert.Equal(new[] { "38", "40" }, bySize.Select(s => s.Label).ToArray());
        Assert.Equal(4, bySize[0].Units);
        Assert.Equal(100m, bySize[0].SharePct);
    }

    [Fact]
    public async Task Summary_ShouldScopeStockToRequestedBranches()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);

        var sut = new GetProductStatsSummary(new ProductStatsReader(ctx, CreateSales(catalog)), CreateBranchServiceMock());

        var result = await sut.Execute(ActorA(), Query(), canSeeCost: true, canSeeRevenue: true);

        Assert.True(result.IsSuccess);
        var totals = result.Value!.Totals;

        Assert.Equal(1, totals.BranchesInScope);
        Assert.Equal(27, totals.StockUnits);            // V3's stock lives in B
        Assert.Single(result.Value.ByBranch);
    }

    // ------------------------------------------------------------------ Variants

    [Fact]
    public async Task Variants_ShouldSortByUnits_AndMaskPerPermission()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);

        var sut = new ListProductStatsVariants(new ProductStatsReader(ctx, CreateSales(catalog)));

        var query = Query();
        query.SortBy = ProductStatsSortBy.Units;
        query.SortDescending = true;

        var visible = await sut.Execute(ActorBoth(), query, canSeeCost: true, canSeeRevenue: true);

        Assert.True(visible.IsSuccess);
        Assert.Equal(4, visible.Value!.TotalCount);
        var top = visible.Value.Items.First();
        Assert.Equal("V1", top.Sku);
        Assert.Equal(4, top.UnitsSold);
        Assert.Equal(18m, top.AverageCost);
        Assert.Equal(27m, top.UnitMargin);
        Assert.Equal(60m, top.UnitMarginPct);
        Assert.Equal(180m, top.NetRevenue);
        Assert.Equal(396m, top.StockValueAtCost);

        var masked = await sut.Execute(ActorBoth(), query, canSeeCost: false, canSeeRevenue: false);

        var maskedTop = masked.Value!.Items.First();
        Assert.Null(maskedTop.AverageCost);
        Assert.Null(maskedTop.UnitMargin);
        Assert.Null(maskedTop.UnitMarginPct);
        Assert.Null(maskedTop.StockValueAtCost);
        Assert.Null(maskedTop.NetRevenue);
        Assert.Equal(4, maskedTop.UnitsSold);           // operational stays
    }

    [Fact]
    public async Task Variants_ShouldMarkDeadStock()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);

        var sut = new ListProductStatsVariants(new ProductStatsReader(ctx, CreateSales(catalog)));

        var result = await sut.Execute(ActorBoth(), Query(), canSeeCost: true, canSeeRevenue: true);

        Assert.True(result.IsSuccess);
        var bySku = result.Value!.Items.ToDictionary(x => x.Sku, x => x);

        Assert.False(bySku["V1"].IsSlowMover);                       // sold today
        Assert.True(bySku["V3"].IsSlowMover);                         // never sold, has stock
        Assert.Null(bySku["V3"].LastSoldAt);
        Assert.Null(bySku["V3"].DaysSinceLastSale);
        Assert.True(bySku["V4"].IsSlowMover);                         // last sold 90 days ago
        Assert.Equal(90, bySku["V4"].DaysSinceLastSale);
        Assert.False(bySku["V2"].IsSlowMover);                        // no stock at all
    }

    [Fact]
    public async Task Variants_ShouldApplyFilters()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);
        var sut = new ListProductStatsVariants(new ProductStatsReader(ctx, CreateSales(catalog)));

        var withStock = Query();
        withStock.WithStock = true;
        var withStockResult = await sut.Execute(ActorBoth(), withStock, canSeeCost: true, canSeeRevenue: true);
        Assert.Equal(3, withStockResult.Value!.TotalCount);          // V2 has no stock

        var slowMovers = Query();
        slowMovers.WithStock = true;
        slowMovers.SlowMoverDays = 60;
        var slowResult = await sut.Execute(ActorBoth(), slowMovers, canSeeCost: true, canSeeRevenue: true);
        Assert.Equal(2, slowResult.Value!.TotalCount);               // V3 + V4
        Assert.All(slowResult.Value.Items, i => Assert.True(i.IsSlowMover));

        // Replenishment: only variants that SELL enter this list. V1 sells 4 in
        // the 30-day window with 22 units of stock → ~23.6 weeks of cover.
        var replenish = Query();
        replenish.MaxWeeksOfCover = 30;
        var replenishResult = await sut.Execute(ActorBoth(), replenish, canSeeCost: true, canSeeRevenue: true);
        Assert.Equal(1, replenishResult.Value!.TotalCount);
        Assert.Equal("V1", replenishResult.Value.Items.Single().Sku);

        // Nothing runs out within 10 weeks: V1 alone has ~23.6.
        var nothingSoon = Query();
        nothingSoon.MaxWeeksOfCover = 10;
        var noneResult = await sut.Execute(ActorBoth(), nothingSoon, canSeeCost: true, canSeeRevenue: true);
        Assert.Equal(0, noneResult.Value!.TotalCount);
    }

    [Fact]
    public async Task Variants_ShouldFallBackToUnits_WhenSortingByHiddenValues()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);
        var sut = new ListProductStatsVariants(new ProductStatsReader(ctx, CreateSales(catalog)));

        // With cost, sorting by margin puts V4 first (margin 30).
        var withCost = Query();
        withCost.SortBy = ProductStatsSortBy.Margin;
        var withCostResult = await sut.Execute(ActorBoth(), withCost, canSeeCost: true, canSeeRevenue: true);
        Assert.Equal("V4", withCostResult.Value!.Items.First().Sku);

        // Without cost the server falls back to units (V1 first) so the order
        // never reveals the hidden margin values.
        var withoutCost = Query();
        withoutCost.SortBy = ProductStatsSortBy.Margin;
        var withoutCostResult = await sut.Execute(ActorBoth(), withoutCost, canSeeCost: false, canSeeRevenue: false);
        Assert.Equal("V1", withoutCostResult.Value!.Items.First().Sku);
    }

    [Fact]
    public async Task Variants_ShouldPaginate()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);
        var sut = new ListProductStatsVariants(new ProductStatsReader(ctx, CreateSales(catalog)));

        var page1 = Query();
        page1.PageSize = 2;
        page1.SortBy = ProductStatsSortBy.Sku;
        page1.SortDescending = false;

        var result = await sut.Execute(ActorBoth(), page1, canSeeCost: true, canSeeRevenue: true);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Items.Count());
        Assert.Equal(4, result.Value.TotalCount);
        Assert.Equal(1, result.Value.Page);
        Assert.Equal(2, result.Value.TotalPages);
        Assert.Equal(new[] { "V1", "V2" }, result.Value.Items.Select(i => i.Sku).ToArray());
    }

    // ------------------------------------------------------------------ Validation

    [Fact]
    public async Task Execute_ShouldRequireDateRange()
    {
        using var ctx = CreateDbContext();
        var catalog = await SeedCatalog(ctx);
        var sut = new GetProductStatsSummary(new ProductStatsReader(ctx, CreateSales(catalog)), CreateBranchServiceMock());

        var missing = new ProductStatsQueryDto();
        var missingResult = await sut.Execute(ActorBoth(), missing, canSeeCost: true, canSeeRevenue: true);
        Assert.False(missingResult.IsSuccess);
        Assert.Equal(ProductStatsErrors.DateRangeRequired, missingResult.Error);

        var inverted = Query();
        inverted.DateFrom = Day.AddDays(10);
        inverted.DateTo = Day;
        var invertedResult = await sut.Execute(ActorBoth(), inverted, canSeeCost: true, canSeeRevenue: true);
        Assert.False(invertedResult.IsSuccess);
        Assert.Equal(ProductStatsErrors.InvalidDateRange, invertedResult.Error);
    }
}
