using FoodDelivery.Common;
using FoodDelivery.DTOs.Restaurant;

namespace FoodDelivery.Service.Interfaces;

public interface IRestaurantAnalyticsService
{
    Task<Result<RestaurantRevenueDashboardDto>> GetRevenueDashboardAsync(
        Guid userId,
        RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken = default);

    Task<Result<RestaurantReportExportFile>> ExportExcelReportAsync(
        Guid userId,
        RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken = default);

    Task<Result<RestaurantReportExportFile>> ExportPdfReportAsync(
        Guid userId,
        RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken = default);
}
