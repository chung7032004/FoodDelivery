namespace FoodDelivery.DTOs.Restaurant;

public class RestaurantAnalyticsQueryDto
{
    public string Granularity { get; set; } = "day";
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public int TopProductsLimit { get; set; } = 10;
    public int TimezoneOffsetMinutes { get; set; } = 420;
}

public class RestaurantRevenueDashboardDto
{
    public Guid RestaurantId { get; set; }
    public string RestaurantName { get; set; } = string.Empty;
    public string Granularity { get; set; } = "day";
    public string FromDate { get; set; } = string.Empty;
    public string ToDate { get; set; } = string.Empty;
    public int TimezoneOffsetMinutes { get; set; }
    public DateTime GeneratedAtUtc { get; set; }
    public RestaurantRevenueSummaryDto Summary { get; set; } = new();
    public List<RestaurantRevenuePointDto> Series { get; set; } = new();
    public List<TopSellingProductDto> TopProducts { get; set; } = new();
    public CancellationBreakdownDto CancellationBreakdown { get; set; } = new();
    public List<PeakHourStatDto> PeakHours { get; set; } = new();
    public List<DayOfWeekStatDto> DayOfWeekStats { get; set; } = new();
    public PeakHourHighlightDto? PeakHourHighlight { get; set; }
}

public class RestaurantRevenueSummaryDto
{
    public decimal GrossFoodRevenue { get; set; }
    public decimal RestaurantVoucherDiscount { get; set; }
    public decimal PlatformVoucherDiscount { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal CostOfGoodsSold { get; set; }
    public decimal GrossProfit { get; set; }
    public decimal GrossMarginPercent { get; set; }
    public decimal AverageOrderValue { get; set; }
    public int TotalOrders { get; set; }
    public int CompletedOrders { get; set; }
    public int CancelledOrders { get; set; }
    public int InProgressOrders { get; set; }
    public decimal CancellationRatePercent { get; set; }
    public int OrdersMissingCost { get; set; }
    public int OrdersUsingFallbackCost { get; set; }
    public decimal CostCoveragePercent { get; set; }
    public decimal PreviousNetRevenue { get; set; }
    public decimal? NetRevenueGrowthPercent { get; set; }
    public decimal PreviousGrossProfit { get; set; }
    public decimal? GrossProfitGrowthPercent { get; set; }
    public int PreviousCompletedOrders { get; set; }
    public decimal? CompletedOrdersGrowthPercent { get; set; }
    public decimal PreviousCancellationRatePercent { get; set; }
    public decimal CancellationRateDeltaPercent { get; set; }
}

public class RestaurantRevenuePointDto
{
    public string PeriodKey { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public decimal GrossFoodRevenue { get; set; }
    public decimal RestaurantVoucherDiscount { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal CostOfGoodsSold { get; set; }
    public decimal GrossProfit { get; set; }
    public decimal GrossMarginPercent { get; set; }
    public int TotalOrders { get; set; }
    public int CompletedOrders { get; set; }
    public int CancelledOrders { get; set; }
    public decimal CancellationRatePercent { get; set; }
    public int OrdersMissingCost { get; set; }
}

public class TopSellingProductDto
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductImage { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public decimal CurrentPrice { get; set; }
    public decimal? CurrentCostPrice { get; set; }
    public int QuantitySold { get; set; }
    public int OrderCount { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal CostOfGoodsSold { get; set; }
    public decimal GrossProfit { get; set; }
    public decimal GrossMarginPercent { get; set; }
    public bool HasMissingCost { get; set; }
    public int CancelledQuantity { get; set; }
    public int RemovedOutOfStockCount { get; set; }
    public decimal CancellationImpactRatePercent { get; set; }
}

public class CancellationBreakdownDto
{
    public int TotalOrders { get; set; }
    public int CancelledOrders { get; set; }
    public decimal CancellationRatePercent { get; set; }
    public decimal EstimatedLostRevenue { get; set; }
    public List<CancellationActorStatDto> ByActor { get; set; } = new();
    public List<CancellationReasonStatDto> TopReasons { get; set; } = new();
}

public class CancellationActorStatDto
{
    public string Actor { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public int Count { get; set; }
    public decimal SharePercent { get; set; }
}

public class CancellationReasonStatDto
{
    public string Reason { get; set; } = string.Empty;
    public int Count { get; set; }
    public decimal SharePercent { get; set; }
}

public class PeakHourStatDto
{
    public int Hour { get; set; }
    public string TimeSlotLabel { get; set; } = string.Empty;
    public int TotalOrders { get; set; }
    public int CompletedOrders { get; set; }
    public int CancelledOrders { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal GrossProfit { get; set; }
    public decimal ShareOfOrdersPercent { get; set; }
}

public class DayOfWeekStatDto
{
    public int DayOfWeek { get; set; } // 1 = Monday .. 7 = Sunday
    public string Label { get; set; } = string.Empty;
    public int TotalOrders { get; set; }
    public int CompletedOrders { get; set; }
    public decimal NetRevenue { get; set; }
    public decimal GrossProfit { get; set; }
}

public class PeakHourHighlightDto
{
    public int BusiestHour { get; set; }
    public string BusiestHourLabel { get; set; } = string.Empty;
    public int BusiestHourOrders { get; set; }
    public int TopRevenueHour { get; set; }
    public string TopRevenueHourLabel { get; set; } = string.Empty;
    public decimal TopRevenueHourAmount { get; set; }
    public string BusiestDayLabel { get; set; } = string.Empty;
    public int BusiestDayOrders { get; set; }
}

public class RestaurantAnalyticsOrderRecord
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ActualDeliveryTimeUtc { get; set; }
    public OrderStatus Status { get; set; }
    public decimal Subtotal { get; set; }
    public decimal FoodDiscountAmount { get; set; }
    public VoucherScope? VoucherScope { get; set; }
    public string CancelReason { get; set; } = string.Empty;
    public OrderActionBy? CancelledByAction { get; set; }
    public List<RestaurantAnalyticsOrderItemRecord> Items { get; set; } = new();
}

public class RestaurantAnalyticsOrderItemRecord
{
    public Guid ProductId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string ProductImage { get; set; } = string.Empty;
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal? UnitCostSnapshot { get; set; }
    public bool IsRemoved { get; set; }
    public string? RemoveReason { get; set; }
}

public class RestaurantProductCostRecord
{
    public Guid ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal? CostPrice { get; set; }
    public string? PrimaryImage { get; set; }
}

public class RestaurantReportExportFile
{
    public byte[] Content { get; set; } = Array.Empty<byte>();
    public string ContentType { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
}
