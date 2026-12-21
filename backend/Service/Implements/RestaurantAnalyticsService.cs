using System.Globalization;
using FoodDelivery.Common;
using FoodDelivery.DTOs.Restaurant;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;

namespace FoodDelivery.Service.Implementations;

public class RestaurantAnalyticsService : IRestaurantAnalyticsService
{
    private readonly IRestaurantRepository _restaurantRepository;

    public RestaurantAnalyticsService(IRestaurantRepository restaurantRepository)
    {
        _restaurantRepository = restaurantRepository;
    }

    public async Task<Result<RestaurantRevenueDashboardDto>> GetRevenueDashboardAsync(
        Guid userId,
        RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken = default)
    {
        query ??= new RestaurantAnalyticsQueryDto();

        var restaurant = await _restaurantRepository.GetRestaurantByUserIdAsync(userId);
        if (restaurant == null || restaurant.ApplicationStatus != RestaurantApplicationStatus.Approved)
            return HttpErrors.NotFound<RestaurantRevenueDashboardDto>(
                "RESTAURANT_NOT_FOUND",
                "Không tìm thấy nhà hàng đã được duyệt của tài khoản này.");

        var normalizedGranularity = NormalizeGranularity(query.Granularity);
        if (normalizedGranularity == null)
            return HttpErrors.BadRequest<RestaurantRevenueDashboardDto>(
                "INVALID_GRANULARITY",
                "Chu kỳ thống kê phải là day (ngày), week (tuần) hoặc month (tháng).");

        var offsetMinutes = Math.Clamp(query.TimezoneOffsetMinutes, -720, 840);
        var topProductsLimit = Math.Clamp(query.TopProductsLimit, 1, 50);

        var nowUtc = DateTime.UtcNow;
        var todayLocal = nowUtc.AddMinutes(offsetMinutes).Date;
        var (fromLocal, toLocal) = ResolveLocalDateRange(normalizedGranularity, query.From, query.To, todayLocal);

        if (fromLocal > toLocal)
            return HttpErrors.BadRequest<RestaurantRevenueDashboardDto>(
                "INVALID_DATE_RANGE",
                "Ngày bắt đầu không được lớn hơn ngày kết thúc.");

        var spanDays = (toLocal - fromLocal).Days + 1;
        var maxSpanDays = normalizedGranularity switch
        {
            "day" => 366,
            "week" => 730,
            _ => 1826
        };
        if (spanDays > maxSpanDays)
            return HttpErrors.BadRequest<RestaurantRevenueDashboardDto>(
                "DATE_RANGE_TOO_LARGE",
                $"Khoảng thời gian vượt quá giới hạn tối đa ({maxSpanDays} ngày) cho chu kỳ đã chọn.");

        var fromUtc = DateTime.SpecifyKind(fromLocal, DateTimeKind.Utc).AddMinutes(-offsetMinutes);
        var toUtcExclusive = DateTime.SpecifyKind(toLocal.AddDays(1), DateTimeKind.Utc).AddMinutes(-offsetMinutes);
        var previousFromUtc = fromUtc.AddDays(-spanDays);

        var allOrders = await _restaurantRepository.GetAnalyticsOrdersAsync(
            restaurant.Id,
            previousFromUtc,
            toUtcExclusive,
            cancellationToken);

        var productCosts = await _restaurantRepository.GetRestaurantProductCostsAsync(
            restaurant.Id,
            cancellationToken);
        var productCostMap = productCosts.ToDictionary(p => p.ProductId);

        var currentOrders = allOrders.Where(o => o.CreatedAtUtc >= fromUtc).ToList();
        var previousOrders = allOrders.Where(o => o.CreatedAtUtc < fromUtc).ToList();

        var currentEvaluated = currentOrders
            .Select(o => EvaluateOrder(o, productCostMap, offsetMinutes))
            .ToList();
        var previousEvaluated = previousOrders
            .Select(o => EvaluateOrder(o, productCostMap, offsetMinutes))
            .ToList();

        var summary = BuildSummary(currentEvaluated, previousEvaluated);
        var series = BuildSeries(normalizedGranularity, fromLocal, toLocal, currentEvaluated);
        var topProducts = BuildTopProducts(currentEvaluated, productCostMap, topProductsLimit);
        var cancellationBreakdown = BuildCancellationBreakdown(currentEvaluated);
        var peakHours = BuildPeakHours(currentEvaluated);
        var dayOfWeekStats = BuildDayOfWeekStats(currentEvaluated);
        var peakHighlight = BuildPeakHighlight(peakHours, dayOfWeekStats);

        return Result<RestaurantRevenueDashboardDto>.Success(new RestaurantRevenueDashboardDto
        {
            RestaurantId = restaurant.Id,
            RestaurantName = restaurant.Name,
            Granularity = normalizedGranularity,
            FromDate = fromLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ToDate = toLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            TimezoneOffsetMinutes = offsetMinutes,
            GeneratedAtUtc = nowUtc,
            Summary = summary,
            Series = series,
            TopProducts = topProducts,
            CancellationBreakdown = cancellationBreakdown,
            PeakHours = peakHours,
            DayOfWeekStats = dayOfWeekStats,
            PeakHourHighlight = peakHighlight
        });
    }

    public async Task<Result<RestaurantReportExportFile>> ExportExcelReportAsync(
        Guid userId,
        RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken = default)
    {
        var dashboardResult = await GetRevenueDashboardAsync(userId, query, cancellationToken);
        if (!dashboardResult.IsSuccess || dashboardResult.Data == null)
            return Result<RestaurantReportExportFile>.Failure(
                dashboardResult.ErrorCode ?? "ANALYTICS_ERROR",
                dashboardResult.Message ?? "Không thể xuất báo cáo Excel.",
                dashboardResult.StatusCode);

        var bytes = RestaurantAnalyticsExcelBuilder.Build(dashboardResult.Data);
        var fileName = BuildExportFileName(dashboardResult.Data, "xlsx");

        return Result<RestaurantReportExportFile>.Success(new RestaurantReportExportFile
        {
            Content = bytes,
            ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            FileName = fileName
        });
    }

    public async Task<Result<RestaurantReportExportFile>> ExportPdfReportAsync(
        Guid userId,
        RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken = default)
    {
        var dashboardResult = await GetRevenueDashboardAsync(userId, query, cancellationToken);
        if (!dashboardResult.IsSuccess || dashboardResult.Data == null)
            return Result<RestaurantReportExportFile>.Failure(
                dashboardResult.ErrorCode ?? "ANALYTICS_ERROR",
                dashboardResult.Message ?? "Không thể xuất báo cáo PDF.",
                dashboardResult.StatusCode);

        var bytes = RestaurantAnalyticsPdfBuilder.Build(dashboardResult.Data);
        var fileName = BuildExportFileName(dashboardResult.Data, "pdf");

        return Result<RestaurantReportExportFile>.Success(new RestaurantReportExportFile
        {
            Content = bytes,
            ContentType = "application/pdf",
            FileName = fileName
        });
    }

    private static string? NormalizeGranularity(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "day";

        return value.Trim().ToLowerInvariant() switch
        {
            "day" or "daily" => "day",
            "week" or "weekly" => "week",
            "month" or "monthly" => "month",
            _ => null
        };
    }

    private static (DateTime FromLocal, DateTime ToLocal) ResolveLocalDateRange(
        string granularity,
        DateTime? from,
        DateTime? to,
        DateTime todayLocal)
    {
        var toLocal = to?.Date ?? todayLocal;
        if (from.HasValue)
            return (from.Value.Date, toLocal);

        var fromLocal = granularity switch
        {
            "day" => toLocal.AddDays(-13),
            "week" => GetMondayOfWeek(toLocal).AddDays(-7 * 11),
            _ => new DateTime(toLocal.Year, toLocal.Month, 1).AddMonths(-11)
        };
        return (fromLocal, toLocal);
    }

    private static DateTime GetMondayOfWeek(DateTime date)
    {
        var diff = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-diff);
    }

    private static EvaluatedOrder EvaluateOrder(
        RestaurantAnalyticsOrderRecord order,
        Dictionary<Guid, RestaurantProductCostRecord> productCostMap,
        int offsetMinutes)
    {
        var createdLocal = DateTime.SpecifyKind(order.CreatedAtUtc, DateTimeKind.Utc).AddMinutes(offsetMinutes);
        var isCompleted = order.Status == OrderStatus.Completed;
        var isCancelled = order.Status == OrderStatus.Cancelled;

        decimal grossFood = 0m;
        decimal restaurantDiscount = 0m;
        decimal platformDiscount = 0m;
        decimal netRevenue = 0m;
        decimal cogs = 0m;
        var hasMissingCost = false;
        var usedFallbackCost = false;

        var evaluatedItems = new List<EvaluatedOrderItem>(order.Items.Count);

        if (isCompleted)
        {
            grossFood = order.Subtotal > 0m
                ? order.Subtotal
                : order.Items.Where(i => !i.IsRemoved).Sum(i => i.UnitPrice * i.Quantity);

            var clampedFoodDiscount = Math.Min(grossFood, Math.Max(0m, order.FoodDiscountAmount));
            if (order.VoucherScope == VoucherScope.Restaurant)
                restaurantDiscount = clampedFoodDiscount;
            else
                platformDiscount = clampedFoodDiscount;

            netRevenue = Math.Max(0m, grossFood - restaurantDiscount);

            var activeItemsGrossSum = order.Items.Where(i => !i.IsRemoved).Sum(i => i.UnitPrice * i.Quantity);

            foreach (var item in order.Items)
            {
                if (item.IsRemoved)
                {
                    evaluatedItems.Add(new EvaluatedOrderItem(item, 0m, 0m, 0m, false));
                    continue;
                }

                decimal resolvedUnitCost;
                var itemMissingCost = false;
                if (item.UnitCostSnapshot.HasValue)
                {
                    resolvedUnitCost = item.UnitCostSnapshot.Value;
                }
                else if (productCostMap.TryGetValue(item.ProductId, out var productCost) && productCost.CostPrice.HasValue)
                {
                    resolvedUnitCost = productCost.CostPrice.Value;
                    usedFallbackCost = true;
                }
                else
                {
                    resolvedUnitCost = 0m;
                    itemMissingCost = true;
                    hasMissingCost = true;
                }

                var itemGross = item.UnitPrice * item.Quantity;
                var itemNet = activeItemsGrossSum > 0m
                    ? netRevenue * (itemGross / activeItemsGrossSum)
                    : itemGross;
                var itemCogs = resolvedUnitCost * item.Quantity;
                cogs += itemCogs;

                evaluatedItems.Add(new EvaluatedOrderItem(item, itemGross, itemNet, itemCogs, itemMissingCost));
            }
        }
        else
        {
            foreach (var item in order.Items)
            {
                evaluatedItems.Add(new EvaluatedOrderItem(item, item.UnitPrice * item.Quantity, 0m, 0m, false));
            }
        }

        return new EvaluatedOrder(
            order,
            createdLocal,
            isCompleted,
            isCancelled,
            grossFood,
            restaurantDiscount,
            platformDiscount,
            netRevenue,
            cogs,
            netRevenue - cogs,
            hasMissingCost,
            usedFallbackCost,
            evaluatedItems);
    }

    private static RestaurantRevenueSummaryDto BuildSummary(
        List<EvaluatedOrder> current,
        List<EvaluatedOrder> previous)
    {
        var completed = current.Where(o => o.IsCompleted).ToList();
        var cancelled = current.Where(o => o.IsCancelled).ToList();
        var inProgress = current.Count - completed.Count - cancelled.Count;

        var grossFood = completed.Sum(o => o.GrossFoodRevenue);
        var restaurantDiscount = completed.Sum(o => o.RestaurantVoucherDiscount);
        var platformDiscount = completed.Sum(o => o.PlatformVoucherDiscount);
        var netRevenue = completed.Sum(o => o.NetRevenue);
        var cogs = completed.Sum(o => o.CostOfGoodsSold);
        var grossProfit = netRevenue - cogs;
        var grossMargin = netRevenue > 0m ? Math.Round(grossProfit / netRevenue * 100m, 2) : 0m;
        var aov = completed.Count > 0 ? Math.Round(netRevenue / completed.Count, 0) : 0m;
        var cancelRate = current.Count > 0 ? Math.Round((decimal)cancelled.Count / current.Count * 100m, 2) : 0m;

        var ordersMissingCost = completed.Count(o => o.HasMissingCost);
        var ordersUsingFallbackCost = completed.Count(o => o.UsedFallbackCost);
        var costCoverage = completed.Count > 0
            ? Math.Round((decimal)(completed.Count - ordersMissingCost) / completed.Count * 100m, 2)
            : 100m;

        var prevCompleted = previous.Where(o => o.IsCompleted).ToList();
        var prevCancelledCount = previous.Count(o => o.IsCancelled);
        var prevNetRevenue = prevCompleted.Sum(o => o.NetRevenue);
        var prevGrossProfit = prevCompleted.Sum(o => o.GrossProfit);
        var prevCancelRate = previous.Count > 0
            ? Math.Round((decimal)prevCancelledCount / previous.Count * 100m, 2)
            : 0m;

        return new RestaurantRevenueSummaryDto
        {
            GrossFoodRevenue = Math.Round(grossFood, 0),
            RestaurantVoucherDiscount = Math.Round(restaurantDiscount, 0),
            PlatformVoucherDiscount = Math.Round(platformDiscount, 0),
            NetRevenue = Math.Round(netRevenue, 0),
            CostOfGoodsSold = Math.Round(cogs, 0),
            GrossProfit = Math.Round(grossProfit, 0),
            GrossMarginPercent = grossMargin,
            AverageOrderValue = aov,
            TotalOrders = current.Count,
            CompletedOrders = completed.Count,
            CancelledOrders = cancelled.Count,
            InProgressOrders = inProgress,
            CancellationRatePercent = cancelRate,
            OrdersMissingCost = ordersMissingCost,
            OrdersUsingFallbackCost = ordersUsingFallbackCost,
            CostCoveragePercent = costCoverage,
            PreviousNetRevenue = Math.Round(prevNetRevenue, 0),
            NetRevenueGrowthPercent = ComputeGrowthPercent(netRevenue, prevNetRevenue),
            PreviousGrossProfit = Math.Round(prevGrossProfit, 0),
            GrossProfitGrowthPercent = ComputeGrowthPercent(grossProfit, prevGrossProfit),
            PreviousCompletedOrders = prevCompleted.Count,
            CompletedOrdersGrowthPercent = ComputeGrowthPercent(completed.Count, prevCompleted.Count),
            PreviousCancellationRatePercent = prevCancelRate,
            CancellationRateDeltaPercent = Math.Round(cancelRate - prevCancelRate, 2)
        };
    }

    private static decimal? ComputeGrowthPercent(decimal current, decimal previous)
    {
        if (previous == 0m)
            return current == 0m ? 0m : null;
        return Math.Round((current - previous) / Math.Abs(previous) * 100m, 2);
    }

    private static List<RestaurantRevenuePointDto> BuildSeries(
        string granularity,
        DateTime fromLocal,
        DateTime toLocal,
        List<EvaluatedOrder> orders)
    {
        var buckets = new List<(string Key, string Label, DateTime Start, DateTime End)>();

        if (granularity == "day")
        {
            for (var day = fromLocal; day <= toLocal; day = day.AddDays(1))
            {
                buckets.Add((
                    day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    day.ToString("dd/MM", CultureInfo.InvariantCulture),
                    day,
                    day));
            }
        }
        else if (granularity == "week")
        {
            var startMonday = GetMondayOfWeek(fromLocal);
            for (var monday = startMonday; monday <= toLocal; monday = monday.AddDays(7))
            {
                var sunday = monday.AddDays(6);
                var clippedStart = monday < fromLocal ? fromLocal : monday;
                var clippedEnd = sunday > toLocal ? toLocal : sunday;
                buckets.Add((
                    monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    $"{clippedStart:dd/MM}-{clippedEnd:dd/MM}",
                    clippedStart,
                    clippedEnd));
            }
        }
        else
        {
            var startMonth = new DateTime(fromLocal.Year, fromLocal.Month, 1);
            var endMonth = new DateTime(toLocal.Year, toLocal.Month, 1);
            for (var month = startMonth; month <= endMonth; month = month.AddMonths(1))
            {
                var monthEnd = month.AddMonths(1).AddDays(-1);
                var clippedStart = month < fromLocal ? fromLocal : month;
                var clippedEnd = monthEnd > toLocal ? toLocal : monthEnd;
                buckets.Add((
                    month.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    month.ToString("MM/yyyy", CultureInfo.InvariantCulture),
                    clippedStart,
                    clippedEnd));
            }
        }

        string GetOrderBucketKey(DateTime localDate) => granularity switch
        {
            "day" => localDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            "week" => GetMondayOfWeek(localDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            _ => new DateTime(localDate.Year, localDate.Month, 1).ToString("yyyy-MM", CultureInfo.InvariantCulture)
        };

        var grouped = orders
            .GroupBy(o => GetOrderBucketKey(o.CreatedLocal.Date))
            .ToDictionary(g => g.Key, g => g.ToList());

        return buckets.Select(bucket =>
        {
            grouped.TryGetValue(bucket.Key, out var bucketOrders);
            bucketOrders ??= new List<EvaluatedOrder>();

            var completed = bucketOrders.Where(o => o.IsCompleted).ToList();
            var cancelledCount = bucketOrders.Count(o => o.IsCancelled);
            var grossFood = completed.Sum(o => o.GrossFoodRevenue);
            var restaurantDiscount = completed.Sum(o => o.RestaurantVoucherDiscount);
            var netRevenue = completed.Sum(o => o.NetRevenue);
            var cogs = completed.Sum(o => o.CostOfGoodsSold);
            var grossProfit = netRevenue - cogs;
            var margin = netRevenue > 0m ? Math.Round(grossProfit / netRevenue * 100m, 2) : 0m;
            var cancelRate = bucketOrders.Count > 0
                ? Math.Round((decimal)cancelledCount / bucketOrders.Count * 100m, 2)
                : 0m;

            return new RestaurantRevenuePointDto
            {
                PeriodKey = bucket.Key,
                Label = bucket.Label,
                PeriodStart = bucket.Start,
                PeriodEnd = bucket.End,
                GrossFoodRevenue = Math.Round(grossFood, 0),
                RestaurantVoucherDiscount = Math.Round(restaurantDiscount, 0),
                NetRevenue = Math.Round(netRevenue, 0),
                CostOfGoodsSold = Math.Round(cogs, 0),
                GrossProfit = Math.Round(grossProfit, 0),
                GrossMarginPercent = margin,
                TotalOrders = bucketOrders.Count,
                CompletedOrders = completed.Count,
                CancelledOrders = cancelledCount,
                CancellationRatePercent = cancelRate,
                OrdersMissingCost = completed.Count(o => o.HasMissingCost)
            };
        }).ToList();
    }

    private static List<TopSellingProductDto> BuildTopProducts(
        List<EvaluatedOrder> orders,
        Dictionary<Guid, RestaurantProductCostRecord> productCostMap,
        int limit)
    {
        var aggregates = new Dictionary<Guid, ProductAggregate>();

        foreach (var order in orders)
        {
            var seenInCompletedOrder = new HashSet<Guid>();

            foreach (var evalItem in order.Items)
            {
                var item = evalItem.Raw;
                if (!aggregates.TryGetValue(item.ProductId, out var agg))
                {
                    productCostMap.TryGetValue(item.ProductId, out var productInfo);
                    agg = new ProductAggregate
                    {
                        ProductId = item.ProductId,
                        ProductName = !string.IsNullOrWhiteSpace(productInfo?.Name)
                            ? productInfo.Name
                            : item.ProductName,
                        ProductImage = !string.IsNullOrWhiteSpace(productInfo?.PrimaryImage)
                            ? productInfo.PrimaryImage!
                            : item.ProductImage,
                        CategoryName = productInfo?.CategoryName ?? string.Empty,
                        CurrentPrice = productInfo?.Price ?? item.UnitPrice,
                        CurrentCostPrice = productInfo?.CostPrice
                    };
                    aggregates[item.ProductId] = agg;
                }

                if (item.IsRemoved)
                {
                    agg.RemovedOutOfStockCount += item.Quantity;
                    continue;
                }

                if (order.IsCompleted)
                {
                    agg.QuantitySold += item.Quantity;
                    if (seenInCompletedOrder.Add(item.ProductId))
                        agg.OrderCount++;
                    agg.GrossRevenue += evalItem.GrossRevenue;
                    agg.NetRevenue += evalItem.NetRevenue;
                    agg.CostOfGoodsSold += evalItem.CostOfGoodsSold;
                    if (evalItem.HasMissingCost)
                        agg.HasMissingCost = true;
                }
                else if (order.IsCancelled)
                {
                    agg.CancelledQuantity += item.Quantity;
                }
            }
        }

        return aggregates.Values
            .Where(a => a.QuantitySold > 0 || a.CancelledQuantity > 0 || a.RemovedOutOfStockCount > 0)
            .Select(a =>
            {
                var netRev = Math.Round(a.NetRevenue, 0);
                var cogs = Math.Round(a.CostOfGoodsSold, 0);
                var profit = netRev - cogs;
                var margin = netRev > 0m ? Math.Round(profit / netRev * 100m, 2) : 0m;
                var totalDemanded = a.QuantitySold + a.CancelledQuantity + a.RemovedOutOfStockCount;
                var impactRate = totalDemanded > 0
                    ? Math.Round((decimal)(a.CancelledQuantity + a.RemovedOutOfStockCount) / totalDemanded * 100m, 2)
                    : 0m;

                return new TopSellingProductDto
                {
                    ProductId = a.ProductId,
                    ProductName = a.ProductName,
                    ProductImage = a.ProductImage,
                    CategoryName = a.CategoryName,
                    CurrentPrice = a.CurrentPrice,
                    CurrentCostPrice = a.CurrentCostPrice,
                    QuantitySold = a.QuantitySold,
                    OrderCount = a.OrderCount,
                    GrossRevenue = Math.Round(a.GrossRevenue, 0),
                    NetRevenue = netRev,
                    CostOfGoodsSold = cogs,
                    GrossProfit = profit,
                    GrossMarginPercent = margin,
                    HasMissingCost = a.HasMissingCost,
                    CancelledQuantity = a.CancelledQuantity,
                    RemovedOutOfStockCount = a.RemovedOutOfStockCount,
                    CancellationImpactRatePercent = impactRate
                };
            })
            .OrderByDescending(p => p.QuantitySold)
            .ThenByDescending(p => p.NetRevenue)
            .ThenByDescending(p => p.CancelledQuantity)
            .Take(limit)
            .ToList();
    }

    private static CancellationBreakdownDto BuildCancellationBreakdown(List<EvaluatedOrder> orders)
    {
        var cancelled = orders.Where(o => o.IsCancelled).ToList();
        var totalCancelled = cancelled.Count;
        var cancelRate = orders.Count > 0
            ? Math.Round((decimal)totalCancelled / orders.Count * 100m, 2)
            : 0m;
        var lostRevenue = cancelled.Sum(o => o.Raw.Subtotal);

        var byActor = cancelled
            .GroupBy(o => MapActorKey(o.Raw.CancelledByAction))
            .Select(group => new CancellationActorStatDto
            {
                Actor = group.Key,
                Label = MapActorLabel(group.Key),
                Count = group.Count(),
                SharePercent = totalCancelled > 0
                    ? Math.Round((decimal)group.Count() / totalCancelled * 100m, 2)
                    : 0m
            })
            .OrderByDescending(a => a.Count)
            .ToList();

        var topReasons = cancelled
            .GroupBy(o => string.IsNullOrWhiteSpace(o.Raw.CancelReason)
                ? "Không ghi rõ lý do"
                : o.Raw.CancelReason.Trim())
            .Select(group => new CancellationReasonStatDto
            {
                Reason = group.Key,
                Count = group.Count(),
                SharePercent = totalCancelled > 0
                    ? Math.Round((decimal)group.Count() / totalCancelled * 100m, 2)
                    : 0m
            })
            .OrderByDescending(r => r.Count)
            .ThenBy(r => r.Reason)
            .Take(8)
            .ToList();

        return new CancellationBreakdownDto
        {
            TotalOrders = orders.Count,
            CancelledOrders = totalCancelled,
            CancellationRatePercent = cancelRate,
            EstimatedLostRevenue = Math.Round(lostRevenue, 0),
            ByActor = byActor,
            TopReasons = topReasons
        };
    }

    private static string MapActorKey(OrderActionBy? actor) => actor switch
    {
        OrderActionBy.Customer => "Customer",
        OrderActionBy.RestaurantOwner or OrderActionBy.RestaurantStaff => "Restaurant",
        OrderActionBy.Shipper => "Shipper",
        OrderActionBy.System => "System",
        OrderActionBy.Admin => "Admin",
        _ => "Unknown"
    };

    private static string MapActorLabel(string key) => key switch
    {
        "Customer" => "Khách hàng",
        "Restaurant" => "Nhà hàng",
        "Shipper" => "Tài xế",
        "System" => "Hệ thống tự hủy",
        "Admin" => "Quản trị viên",
        _ => "Không xác định"
    };

    private static List<PeakHourStatDto> BuildPeakHours(List<EvaluatedOrder> orders)
    {
        var totalOrders = orders.Count;
        var byHour = orders
            .GroupBy(o => o.CreatedLocal.Hour)
            .ToDictionary(g => g.Key, g => g.ToList());

        return Enumerable.Range(0, 24).Select(hour =>
        {
            byHour.TryGetValue(hour, out var hourOrders);
            hourOrders ??= new List<EvaluatedOrder>();

            var completed = hourOrders.Where(o => o.IsCompleted).ToList();
            var cancelledCount = hourOrders.Count(o => o.IsCancelled);
            var netRevenue = completed.Sum(o => o.NetRevenue);
            var grossProfit = completed.Sum(o => o.GrossProfit);

            return new PeakHourStatDto
            {
                Hour = hour,
                TimeSlotLabel = $"{hour:00}:00 - {(hour + 1) % 24:00}:00",
                TotalOrders = hourOrders.Count,
                CompletedOrders = completed.Count,
                CancelledOrders = cancelledCount,
                NetRevenue = Math.Round(netRevenue, 0),
                GrossProfit = Math.Round(grossProfit, 0),
                ShareOfOrdersPercent = totalOrders > 0
                    ? Math.Round((decimal)hourOrders.Count / totalOrders * 100m, 2)
                    : 0m
            };
        }).ToList();
    }

    private static List<DayOfWeekStatDto> BuildDayOfWeekStats(List<EvaluatedOrder> orders)
    {
        var labels = new Dictionary<int, string>
        {
            [1] = "Thứ 2",
            [2] = "Thứ 3",
            [3] = "Thứ 4",
            [4] = "Thứ 5",
            [5] = "Thứ 6",
            [6] = "Thứ 7",
            [7] = "Chủ nhật"
        };

        var grouped = orders
            .GroupBy(o => o.CreatedLocal.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)o.CreatedLocal.DayOfWeek)
            .ToDictionary(g => g.Key, g => g.ToList());

        return Enumerable.Range(1, 7).Select(dayIndex =>
        {
            grouped.TryGetValue(dayIndex, out var dayOrders);
            dayOrders ??= new List<EvaluatedOrder>();
            var completed = dayOrders.Where(o => o.IsCompleted).ToList();

            return new DayOfWeekStatDto
            {
                DayOfWeek = dayIndex,
                Label = labels[dayIndex],
                TotalOrders = dayOrders.Count,
                CompletedOrders = completed.Count,
                NetRevenue = Math.Round(completed.Sum(o => o.NetRevenue), 0),
                GrossProfit = Math.Round(completed.Sum(o => o.GrossProfit), 0)
            };
        }).ToList();
    }

    private static PeakHourHighlightDto? BuildPeakHighlight(
        List<PeakHourStatDto> peakHours,
        List<DayOfWeekStatDto> dayOfWeekStats)
    {
        var busiestHour = peakHours
            .OrderByDescending(h => h.TotalOrders)
            .ThenByDescending(h => h.NetRevenue)
            .FirstOrDefault();

        if (busiestHour == null || busiestHour.TotalOrders == 0)
            return null;

        var topRevenueHour = peakHours
            .OrderByDescending(h => h.NetRevenue)
            .ThenByDescending(h => h.TotalOrders)
            .First();

        var busiestDay = dayOfWeekStats
            .OrderByDescending(d => d.TotalOrders)
            .ThenByDescending(d => d.NetRevenue)
            .First();

        return new PeakHourHighlightDto
        {
            BusiestHour = busiestHour.Hour,
            BusiestHourLabel = busiestHour.TimeSlotLabel,
            BusiestHourOrders = busiestHour.TotalOrders,
            TopRevenueHour = topRevenueHour.Hour,
            TopRevenueHourLabel = topRevenueHour.TimeSlotLabel,
            TopRevenueHourAmount = topRevenueHour.NetRevenue,
            BusiestDayLabel = busiestDay.Label,
            BusiestDayOrders = busiestDay.TotalOrders
        };
    }

    private static string BuildExportFileName(RestaurantRevenueDashboardDto data, string extension)
    {
        return $"bao-cao-doanh-thu-{data.Granularity}-{data.FromDate}-den-{data.ToDate}.{extension}";
    }

    private sealed record EvaluatedOrder(
        RestaurantAnalyticsOrderRecord Raw,
        DateTime CreatedLocal,
        bool IsCompleted,
        bool IsCancelled,
        decimal GrossFoodRevenue,
        decimal RestaurantVoucherDiscount,
        decimal PlatformVoucherDiscount,
        decimal NetRevenue,
        decimal CostOfGoodsSold,
        decimal GrossProfit,
        bool HasMissingCost,
        bool UsedFallbackCost,
        List<EvaluatedOrderItem> Items);

    private sealed record EvaluatedOrderItem(
        RestaurantAnalyticsOrderItemRecord Raw,
        decimal GrossRevenue,
        decimal NetRevenue,
        decimal CostOfGoodsSold,
        bool HasMissingCost);

    private sealed class ProductAggregate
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
        public bool HasMissingCost { get; set; }
        public int CancelledQuantity { get; set; }
        public int RemovedOutOfStockCount { get; set; }
    }
}
