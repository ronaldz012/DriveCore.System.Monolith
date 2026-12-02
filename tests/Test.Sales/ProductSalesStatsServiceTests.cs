using Common.Contracts.sales;
using Module.Sales.Domain;
using Module.Sales.Infrastructure;

namespace Test.Sales;

public class ProductSalesStatsServiceTests
{
    private static readonly Guid TenantId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid BranchA = Guid.NewGuid();
    private static readonly Guid BranchB = Guid.NewGuid();
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid CashClosureId = Guid.NewGuid();
    private static readonly Guid Variant1 = Guid.NewGuid();
    private static readonly Guid Variant2 = Guid.NewGuid();
    private static readonly DateTime Day = new(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task GetAggregates_ShouldGroupPerBranchAndVariant_AndNetReturns()
    {
        var tenantCtx = TestSalesDbContextFactory.CreateTenantContext(TenantId);
        using var dbContext = TestSalesDbContextFactory.Create(tenantCtx);

        // Branch A: 2 sold of V1 (S/ 5 off each) + 1 return of V1.
        dbContext.Sales.Add(BuildSale(BranchA, SaleType.Sale, Day.AddHours(10), 90m, Variant1, price: 50m, qty: 2, cost: 20m, discount: 5m));
        dbContext.Sales.Add(BuildSale(BranchA, SaleType.Return, Day.AddHours(11), -45m, Variant1, price: 45m, qty: -1, cost: 20m, discount: 0m));
        // Branch B: 1 sold of V1 and 3 sold of V2.
        dbContext.Sales.Add(BuildSale(BranchB, SaleType.Sale, Day.AddHours(12), 50m, Variant1, price: 50m, qty: 1, cost: 20m, discount: 0m));
        dbContext.Sales.Add(BuildSale(BranchB, SaleType.Sale, Day.AddHours(13), 60m, Variant2, price: 20m, qty: 3, cost: 8m, discount: 0m));
        // Outside the requested window: ignored.
        dbContext.Sales.Add(BuildSale(BranchB, SaleType.Sale, Day.AddDays(5), 50m, Variant1, price: 50m, qty: 1, cost: 20m, discount: 0m));
        await dbContext.SaveChangesAsync();

        var sut = new ProductSalesStatsService(dbContext);

        var aggregates = await sut.GetAggregates([BranchA, BranchB], Day, Day.AddDays(1));

        Assert.Equal(3, aggregates.Count);

        var a = Assert.Single(aggregates.Where(x => x.BranchId == BranchA));
        Assert.Equal(Variant1, a.VariantId);
        Assert.Equal(2, a.UnitsSold);
        Assert.Equal(1, a.UnitsReturned);
        Assert.Equal(1, a.NetUnits);
        Assert.Equal(45m, a.NetRevenue);          // 90 - 45
        Assert.Equal(10m, a.DiscountAmount);      // 5 * 2 (return nets nothing)

        var b1 = Assert.Single(aggregates.Where(x => x.BranchId == BranchB && x.VariantId == Variant1));
        Assert.Equal(1, b1.UnitsSold);
        Assert.Equal(0, b1.UnitsReturned);
        Assert.Equal(50m, b1.NetRevenue);

        var b2 = Assert.Single(aggregates.Where(x => x.BranchId == BranchB && x.VariantId == Variant2));
        Assert.Equal(3, b2.UnitsSold);
        Assert.Equal(60m, b2.NetRevenue);
    }

    [Fact]
    public async Task GetAggregates_ShouldOnlyIncludeRequestedBranches()
    {
        var tenantCtx = TestSalesDbContextFactory.CreateTenantContext(TenantId);
        using var dbContext = TestSalesDbContextFactory.Create(tenantCtx);

        dbContext.Sales.Add(BuildSale(BranchA, SaleType.Sale, Day.AddHours(10), 90m, Variant1, price: 45m, qty: 2, cost: 20m, discount: 0m));
        dbContext.Sales.Add(BuildSale(BranchB, SaleType.Sale, Day.AddHours(11), 50m, Variant1, price: 50m, qty: 1, cost: 20m, discount: 0m));
        await dbContext.SaveChangesAsync();

        var sut = new ProductSalesStatsService(dbContext);

        var aggregates = await sut.GetAggregates([BranchA], Day, Day.AddDays(1));

        var only = Assert.Single(aggregates);
        Assert.Equal(BranchA, only.BranchId);
        Assert.Equal(2, only.UnitsSold);
    }

    [Fact]
    public async Task GetLastSoldDates_ShouldTakeLastSale_IgnoringReturns()
    {
        var tenantCtx = TestSalesDbContextFactory.CreateTenantContext(TenantId);
        using var dbContext = TestSalesDbContextFactory.Create(tenantCtx);

        var soldAt = Day.AddHours(10);
        dbContext.Sales.Add(BuildSale(BranchA, SaleType.Sale, soldAt, 90m, Variant1, price: 45m, qty: 2, cost: 20m, discount: 0m));
        // A return happens LATER: it must not move the last-sold date.
        dbContext.Sales.Add(BuildSale(BranchA, SaleType.Return, Day.AddHours(16), -45m, Variant1, price: 45m, qty: -1, cost: 20m, discount: 0m));
        await dbContext.SaveChangesAsync();

        var sut = new ProductSalesStatsService(dbContext);

        var lastSold = await sut.GetLastSoldDates([BranchA]);

        Assert.Equal(soldAt, Assert.Single(lastSold).Value);
    }

    private static Sale BuildSale(
        Guid branchId,
        SaleType type,
        DateTime createdAt,
        decimal total,
        Guid variantId,
        decimal price,
        int qty,
        decimal cost,
        decimal discount)
    {
        var saleId = Guid.NewGuid();
        var sale = new Sale
        {
            Id = saleId,
            Number = 1,
            BranchId = branchId,
            SoldById = UserId,
            SoldByName = "Test User",
            CreatedBy = UserId,
            CreatedByName = "Test User",
            CashRegisterClosureId = CashClosureId,
            DocumentType = DocumentType.Ticket,
            Type = type,
            TotalAmount = total,
            CreatedAt = createdAt,
            TenantId = TenantId
        };

        sale.SaleItems.Add(new SaleItem
        {
            Id = Guid.NewGuid(),
            SaleId = saleId,
            ProductVariantId = variantId,
            ProductSku = "SKU-001",
            ProductDisplayName = "Test Variant",
            Quantity = qty,
            UnitPrice = price,
            UnitCost = cost,
            DiscountAmount = discount,
            FinalPrice = (price - discount) * qty,
            CreatedAt = createdAt,
            TenantId = TenantId
        });

        return sale;
    }
}
