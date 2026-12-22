using System.Text;
using ClosedXML.Excel;
using FoodDelivery.DTOs.Restaurant;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Service.Implementations;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Tests;

public class RestaurantAnalyticsTests
{
    [Fact]
    public async Task GetRevenueDashboard_ComputesNetRevenueProfitTopProductsPeakHoursAndCancellations()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var owner = CreateUser("owner");
        var customer = CreateUser("customer");
        var restaurant = CreateRestaurant(owner, "Phở Gia Truyền Hà Nội");
        var otherRestaurant = CreateRestaurant(CreateUser("other"), "Quán Khác");

        var category = new Category
        {
            Id = Guid.NewGuid(),
            Name = "Món nước",
            Restaurant = restaurant,
            CreatedAt = DateTime.UtcNow
        };
        var pho = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Phở Bò Tái",
            Category = category,
            Restaurant = restaurant,
            Price = 50000m,
            CostPrice = 22000m
        };
        var bunBo = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Bún Bò Huế",
            Category = category,
            Restaurant = restaurant,
            Price = 60000m,
            CostPrice = 28000m
        };
        var traDa = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Trà Đá",
            Category = category,
            Restaurant = restaurant,
            Price = 10000m,
            CostPrice = null
        };

        var restaurantVoucher = new Voucher
        {
            Id = Guid.NewGuid(),
            Code = "QUAN10K",
            Title = "Giảm 10k quán",
            Scope = VoucherScope.Restaurant,
            Restaurant = restaurant,
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = 10000m,
            CreatedByUser = owner,
            StartAt = DateTime.UtcNow.AddDays(-30),
            EndAt = DateTime.UtcNow.AddDays(30)
        };
        var platformVoucher = new Voucher
        {
            Id = Guid.NewGuid(),
            Code = "SAN15K",
            Title = "Sàn trợ giá 15k",
            Scope = VoucherScope.Platform,
            DiscountType = VoucherDiscountType.FixedAmount,
            DiscountValue = 15000m,
            CreatedByUser = owner,
            StartAt = DateTime.UtcNow.AddDays(-30),
            EndAt = DateTime.UtcNow.AddDays(30)
        };

        context.Users.AddRange(owner, customer, otherRestaurant.Owner!);
        context.Restaurants.AddRange(restaurant, otherRestaurant);
        context.Categories.Add(category);
        context.Products.AddRange(pho, bunBo, traDa);
        context.Vouchers.AddRange(restaurantVoucher, platformVoucher);

        // Current period: 2026-12-10 to 2026-12-12 (local UTC+7)
        // Order 1: 2026-12-10 12:15 local (05:15 UTC) -> Completed, Restaurant voucher 10,000
        // 2x Phở (unit 50k, snapshot cost 20k) + 1x Trà Đá (removed out-of-stock)
        // Subtotal = 100k, RestaurantDiscount = 10k -> NetRevenue = 90k, COGS = 40k, Profit = 50k
        var order1 = new Order
        {
            Customer = customer,
            Restaurant = restaurant,
            OrderCode = "ORD-001",
            Subtotal = 100000m,
            FoodDiscountAmount = 10000m,
            Voucher = restaurantVoucher,
            VoucherCode = restaurantVoucher.Code,
            TotalAmount = 90000m,
            CreatedAt = new DateTime(2026, 12, 10, 5, 15, 0, DateTimeKind.Utc),
            OrderDetail = new OrderDetail
            {
                Status = OrderStatus.Completed,
                ActualDeliveryTime = new DateTime(2026, 12, 10, 5, 45, 0, DateTimeKind.Utc)
            },
            OrderItems = new List<OrderItem>
            {
                new() { ProductId = pho.Id, ProductName = pho.Name, Quantity = 2, UnitPrice = 50000m, UnitCostSnapshot = 20000m },
                new() { ProductId = traDa.Id, ProductName = traDa.Name, Quantity = 1, UnitPrice = 10000m, UnitCostSnapshot = null, IsRemoved = true, RemoveReason = "Out of stock" }
            }
        };

        // Order 2: 2026-12-10 12:40 local (05:40 UTC) -> Completed, Platform voucher 15,000 (not deducted from restaurant net revenue)
        // 1x Bún Bò (unit 60k, snapshot null -> falls back to Product.CostPrice 28k) + 1x Trà Đá (no cost at all)
        // Subtotal = 70k, RestaurantDiscount = 0 -> NetRevenue = 70k, COGS = 28k, Profit = 42k, OrdersMissingCost = 1, OrdersUsingFallbackCost = 1
        var order2 = new Order
        {
            Customer = customer,
            Restaurant = restaurant,
            OrderCode = "ORD-002",
            Subtotal = 70000m,
            FoodDiscountAmount = 15000m,
            Voucher = platformVoucher,
            VoucherCode = platformVoucher.Code,
            TotalAmount = 55000m,
            CreatedAt = new DateTime(2026, 12, 10, 5, 40, 0, DateTimeKind.Utc),
            OrderDetail = new OrderDetail
            {
                Status = OrderStatus.Completed,
                ActualDeliveryTime = new DateTime(2026, 12, 10, 6, 10, 0, DateTimeKind.Utc)
            },
            OrderItems = new List<OrderItem>
            {
                new() { ProductId = bunBo.Id, ProductName = bunBo.Name, Quantity = 1, UnitPrice = 60000m, UnitCostSnapshot = null },
                new() { ProductId = traDa.Id, ProductName = traDa.Name, Quantity = 1, UnitPrice = 10000m, UnitCostSnapshot = null }
            }
        };

        // Order 3: 2026-12-11 19:20 local (12:20 UTC) -> Cancelled by Customer
        var order3 = new Order
        {
            Customer = customer,
            Restaurant = restaurant,
            OrderCode = "ORD-003",
            Subtotal = 50000m,
            TotalAmount = 50000m,
            CreatedAt = new DateTime(2026, 12, 11, 12, 20, 0, DateTimeKind.Utc),
            OrderDetail = new OrderDetail
            {
                Status = OrderStatus.Cancelled,
                CancelReason = "Đặt nhầm địa chỉ"
            },
            OrderItems = new List<OrderItem>
            {
                new() { ProductId = pho.Id, ProductName = pho.Name, Quantity = 1, UnitPrice = 50000m, UnitCostSnapshot = 22000m }
            },
            OrderStatusHistories = new List<OrderStatusHistory>
            {
                new()
                {
                    Status = OrderStatus.Cancelled,
                    ActionBy = OrderActionBy.Customer,
                    ChangeByUser = customer,
                    ChangedAt = new DateTime(2026, 12, 11, 12, 25, 0, DateTimeKind.Utc),
                    Note = "Khách hủy"
                }
            }
        };

        // Order 4: Previous period (2026-12-08 11:00 local = 04:00 UTC) -> Completed
        // 1x Phở -> NetRevenue = 50k, COGS = 20k, Profit = 30k
        var prevOrder = new Order
        {
            Customer = customer,
            Restaurant = restaurant,
            OrderCode = "ORD-PREV",
            Subtotal = 50000m,
            TotalAmount = 50000m,
            CreatedAt = new DateTime(2026, 12, 8, 4, 0, 0, DateTimeKind.Utc),
            OrderDetail = new OrderDetail { Status = OrderStatus.Completed },
            OrderItems = new List<OrderItem>
            {
                new() { ProductId = pho.Id, ProductName = pho.Name, Quantity = 1, UnitPrice = 50000m, UnitCostSnapshot = 20000m }
            }
        };

        // Other restaurant order (must be excluded!)
        var foreignOrder = new Order
        {
            Customer = customer,
            Restaurant = otherRestaurant,
            OrderCode = "ORD-OTHER",
            Subtotal = 999000m,
            TotalAmount = 999000m,
            CreatedAt = new DateTime(2026, 12, 10, 5, 30, 0, DateTimeKind.Utc),
            OrderDetail = new OrderDetail { Status = OrderStatus.Completed }
        };

        context.Orders.AddRange(order1, order2, order3, prevOrder, foreignOrder);
        await context.SaveChangesAsync();

        var repo = new RestaurantRepository(context);
        var service = new RestaurantAnalyticsService(repo);

        var query = new RestaurantAnalyticsQueryDto
        {
            Granularity = "day",
            From = new DateTime(2026, 12, 10),
            To = new DateTime(2026, 12, 12),
            TimezoneOffsetMinutes = 420
        };

        var result = await service.GetRevenueDashboardAsync(owner.Id, query);

        Assert.True(result.IsSuccess);
        var data = result.Data!;

        // Summary assertions
        Assert.Equal(170000m, data.Summary.GrossFoodRevenue);
        Assert.Equal(10000m, data.Summary.RestaurantVoucherDiscount);
        Assert.Equal(15000m, data.Summary.PlatformVoucherDiscount);
        Assert.Equal(160000m, data.Summary.NetRevenue);
        Assert.Equal(68000m, data.Summary.CostOfGoodsSold);
        Assert.Equal(92000m, data.Summary.GrossProfit);
        Assert.Equal(57.5m, data.Summary.GrossMarginPercent);
        Assert.Equal(80000m, data.Summary.AverageOrderValue);
        Assert.Equal(3, data.Summary.TotalOrders);
        Assert.Equal(2, data.Summary.CompletedOrders);
        Assert.Equal(1, data.Summary.CancelledOrders);
        Assert.Equal(33.33m, data.Summary.CancellationRatePercent);
        Assert.Equal(1, data.Summary.OrdersMissingCost);
        Assert.Equal(1, data.Summary.OrdersUsingFallbackCost);
        Assert.Equal(50m, data.Summary.CostCoveragePercent);

        // Previous period comparison (50k -> 160k = +220%)
        Assert.Equal(50000m, data.Summary.PreviousNetRevenue);
        Assert.Equal(220m, data.Summary.NetRevenueGrowthPercent);

        // Daily series (3 continuous days: Dec 10, 11, 12)
        Assert.Equal(3, data.Series.Count);
        Assert.Equal("2026-12-10", data.Series[0].PeriodKey);
        Assert.Equal(160000m, data.Series[0].NetRevenue);
        Assert.Equal(92000m, data.Series[0].GrossProfit);
        Assert.Equal("2026-12-11", data.Series[1].PeriodKey);
        Assert.Equal(1, data.Series[1].CancelledOrders);
        Assert.Equal(100m, data.Series[1].CancellationRatePercent);
        Assert.Equal("2026-12-12", data.Series[2].PeriodKey);
        Assert.Equal(0, data.Series[2].TotalOrders);

        // Top products
        Assert.Equal(3, data.TopProducts.Count);
        var topPho = data.TopProducts[0];
        Assert.Equal("Phở Bò Tái", topPho.ProductName);
        Assert.Equal(2, topPho.QuantitySold);
        Assert.Equal(90000m, topPho.NetRevenue);
        Assert.Equal(40000m, topPho.CostOfGoodsSold);
        Assert.Equal(50000m, topPho.GrossProfit);
        Assert.Equal(1, topPho.CancelledQuantity);

        var topTraDa = data.TopProducts.Single(p => p.ProductId == traDa.Id);
        Assert.Equal(1, topTraDa.RemovedOutOfStockCount);
        Assert.True(topTraDa.HasMissingCost);

        // Cancellation breakdown
        Assert.Equal(50000m, data.CancellationBreakdown.EstimatedLostRevenue);
        Assert.Single(data.CancellationBreakdown.ByActor);
        Assert.Equal("Customer", data.CancellationBreakdown.ByActor[0].Actor);
        Assert.Equal("Đặt nhầm địa chỉ", data.CancellationBreakdown.TopReasons[0].Reason);

        // Peak hours (UTC+7: Order 1 & 2 at 12:xx, Order 3 at 19:xx)
        Assert.Equal(24, data.PeakHours.Count);
        Assert.Equal(2, data.PeakHours[12].TotalOrders);
        Assert.Equal(160000m, data.PeakHours[12].NetRevenue);
        Assert.Equal(1, data.PeakHours[19].CancelledOrders);
        Assert.NotNull(data.PeakHourHighlight);
        Assert.Equal(12, data.PeakHourHighlight!.BusiestHour);
        Assert.Equal(12, data.PeakHourHighlight.TopRevenueHour);

        // Excel export produces valid 5-sheet workbook
        var excelResult = await service.ExportExcelReportAsync(owner.Id, query);
        Assert.True(excelResult.IsSuccess);
        Assert.NotEmpty(excelResult.Data!.Content);
        using (var ms = new MemoryStream(excelResult.Data.Content))
        using (var wb = new XLWorkbook(ms))
        {
            Assert.Equal(5, wb.Worksheets.Count);
            Assert.True(wb.Worksheets.Contains("TongQuan"));
            Assert.True(wb.Worksheets.Contains("DoanhThuLoiNhuan"));
            Assert.True(wb.Worksheets.Contains("TopMonBanChay"));
            Assert.True(wb.Worksheets.Contains("KhungGioCaoDiem"));
            Assert.True(wb.Worksheets.Contains("PhanTichHuyDon"));
            Assert.Equal(160000d, wb.Worksheet("TongQuan").Cell(10, 2).GetDouble());
        }

        // PDF export produces valid PDF 1.4 binary with transliterated restaurant name
        var pdfResult = await service.ExportPdfReportAsync(owner.Id, query);
        Assert.True(pdfResult.IsSuccess);
        var pdfText = Encoding.Latin1.GetString(pdfResult.Data!.Content);
        Assert.StartsWith("%PDF-1.4", pdfText);
        Assert.EndsWith("%%EOF", pdfText.TrimEnd());
        Assert.Contains("Pho Gia Truyen Ha Noi", pdfText);
        Assert.Contains("Pho Bo Tai", pdfText);
    }

    [Fact]
    public async Task GetRevenueDashboard_SupportsWeeklyAndMonthlyGranularitiesAndValidation()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var owner = CreateUser("owner");
        var restaurant = CreateRestaurant(owner, "Bếp Nhà");
        context.Users.Add(owner);
        context.Restaurants.Add(restaurant);
        await context.SaveChangesAsync();

        var service = new RestaurantAnalyticsService(new RestaurantRepository(context));

        var invalidGran = await service.GetRevenueDashboardAsync(owner.Id, new RestaurantAnalyticsQueryDto
        {
            Granularity = "quarter"
        });
        Assert.False(invalidGran.IsSuccess);
        Assert.Equal("INVALID_GRANULARITY", invalidGran.ErrorCode);

        var invalidRange = await service.GetRevenueDashboardAsync(owner.Id, new RestaurantAnalyticsQueryDto
        {
            Granularity = "day",
            From = new DateTime(2026, 12, 20),
            To = new DateTime(2026, 12, 10)
        });
        Assert.False(invalidRange.IsSuccess);
        Assert.Equal("INVALID_DATE_RANGE", invalidRange.ErrorCode);

        var weekly = await service.GetRevenueDashboardAsync(owner.Id, new RestaurantAnalyticsQueryDto
        {
            Granularity = "week",
            From = new DateTime(2026, 11, 2),
            To = new DateTime(2026, 11, 22)
        });
        Assert.True(weekly.IsSuccess);
        Assert.Equal("week", weekly.Data!.Granularity);
        Assert.Equal(3, weekly.Data.Series.Count);

        var monthly = await service.GetRevenueDashboardAsync(owner.Id, new RestaurantAnalyticsQueryDto
        {
            Granularity = "month",
            From = new DateTime(2026, 1, 1),
            To = new DateTime(2026, 4, 30)
        });
        Assert.True(monthly.IsSuccess);
        Assert.Equal("month", monthly.Data!.Granularity);
        Assert.Equal(4, monthly.Data.Series.Count);
        Assert.Equal("01/2026", monthly.Data.Series[0].Label);
        Assert.Equal("04/2026", monthly.Data.Series[3].Label);
    }

    private static User CreateUser(string name) => new()
    {
        FullName = name,
        Email = $"{name}-{Guid.NewGuid():N}@example.test",
        Phone = "0900000000"
    };

    private static Restaurant CreateRestaurant(User owner, string name) => new()
    {
        Owner = owner,
        OwnerId = owner.Id,
        Name = name,
        Address = "123 Lê Lợi, Q.1",
        Phone = "0900000000",
        ApplicationStatus = RestaurantApplicationStatus.Approved
    };
}
