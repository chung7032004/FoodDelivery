using FoodDelivery.DTOs.Restaurant;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionConstants = FoodDelivery.Constants.Permissions;
namespace FoodDelivery.Controllers;
[ApiController]
[Route("api/restaurant")]
public class RestaurantController : ControllerBase
{
    private readonly IRestaurantService _restaurantService;
    private readonly IRestaurantAnalyticsService _restaurantAnalyticsService;

    public RestaurantController(
        IRestaurantService restaurantService,
        IRestaurantAnalyticsService restaurantAnalyticsService)
    {
        _restaurantService = restaurantService;
        _restaurantAnalyticsService = restaurantAnalyticsService;
    }

    [AllowAnonymous]
    [HttpGet("public/{restaurantId:guid}")]
    public async Task<IActionResult> GetPublicRestaurant(Guid restaurantId)
    {
        var result = await _restaurantService.GetPublicRestaurantAsync(restaurantId);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Restaurants.Apply)]
    [HttpGet("application/me")]
    public async Task<IActionResult> GetMyApplication()
    {
        var result = await _restaurantService.GetMyApplicationAsync(User.GetUserId());
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Restaurants.ViewApplications)]
    [HttpGet("admin")]
    public async Task<IActionResult> GetRestaurantsForAdmin([FromQuery] int page = 1, [FromQuery] int pageSize = 10, [FromQuery] RestaurantApplicationStatus? status = null)
    {
        var result = await _restaurantService.GetRestaurantsForAdminAsync(page, pageSize, status);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Restaurants.ReviewApplications)]
    [HttpPut("admin/{restaurantId:guid}/review")]
    public async Task<IActionResult> ReviewRestaurant(Guid restaurantId, [FromBody] ReviewRestaurantRequest request)
    {
        var result = await _restaurantService.ReviewRestaurantApplicationAsync(restaurantId, User.GetUserId(), request);
        return result.ToActionResult();
    }

    [HttpGet("profile")]
    [HasPermission(PermissionConstants.Restaurants.View)]
    public async Task<IActionResult> GetProfile()
    {
        var userId = User.GetUserId();
        var result = await _restaurantService.GetMyRestaurantAsync(userId);
        if (!result.IsSuccess)
            return result.ErrorCode switch
            {
                "RESTAURANT_NOT_FOUND" => NotFound(result),
                _ => BadRequest(result)
            };
        return Ok(result);
    }

    [HttpGet("status")]
    [HasPermission(PermissionConstants.Restaurants.ManageSettings)]
    public async Task<IActionResult> GetStatus()
    {
        var userId = User.GetUserId();
        var result = await _restaurantService.GetStatusRestaurantAsync(userId);
        if (!result.IsSuccess)
            return result.ErrorCode switch
            {
                "RESTAURANT_NOT_FOUND" => NotFound(result),
                _ => BadRequest(result)
            };
        return Ok(result);
    }

    [HttpPut("open")]
    [HasPermission(PermissionConstants.Restaurants.ManageSettings)]
    public async Task<IActionResult> Open()
    {
        var userId = User.GetUserId();
        var result = await _restaurantService.OpenRestaurantAsync(userId);
        if (!result.IsSuccess)
            return result.ErrorCode switch
            {
                "RESTAURANT_NOT_FOUND" => NotFound(result),
                "RESTAURANT_ALREADY_OPEN" => BadRequest(result),
                _ => BadRequest(result)
            };
        return Ok(result);
    }

    [HttpPut("close")]
    [HasPermission(PermissionConstants.Restaurants.ManageSettings)]
    public async Task<IActionResult> Close([FromBody] CloseRestaurantRequest request)
    {
        var userId = User.GetUserId();
        var result = await _restaurantService.CloseRestaurantAsync(userId, request);
        if (!result.IsSuccess)
            return result.ErrorCode switch
            {
                "RESTAURANT_NOT_FOUND" => NotFound(result),
                "RESTAURANT_ALREADY_CLOSE" => BadRequest(result),
                _ => BadRequest(result)
            };
        return Ok(result);
    }

    [HttpPut("profile")]
    [HasPermission(PermissionConstants.Restaurants.UpdateProfile)]
    public async Task<IActionResult> UpdateProfile([FromBody] UpdateRestaurantProfileRequest request)
    {
        var userId = User.GetUserId();
        var result = await _restaurantService.UpdateRestaurantAsync(userId, request);
        if (!result.IsSuccess)
            return result.ErrorCode switch
            {
                "RESTAURANT_NOT_FOUND" => NotFound(result),
                _ => BadRequest(result)
            };
        return Ok(result);
    }

    [HasPermission(PermissionConstants.Restaurants.Apply)]
    [HttpPost("register")]
    public async Task<IActionResult> RegisterRestaurant([FromBody] RegisterRestaurantRequest request)
    {
        var userId = User.GetUserId();
        var result = await _restaurantService.RegisterRestaurantAsync(userId, request);
        return result.ToActionResult();
    }

    [HttpGet("analytics")]
    [HasPermission(PermissionConstants.Restaurants.ViewRevenue)]
    public async Task<IActionResult> GetRevenueAnalytics(
        [FromQuery] RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken)
    {
        var result = await _restaurantAnalyticsService.GetRevenueDashboardAsync(
            User.GetUserId(),
            query,
            cancellationToken);
        return result.ToActionResult();
    }

    [HttpGet("analytics/export/excel")]
    [HasPermission(PermissionConstants.Restaurants.ViewRevenue)]
    [Produces("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    public async Task<IActionResult> ExportRevenueExcel(
        [FromQuery] RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken)
    {
        var result = await _restaurantAnalyticsService.ExportExcelReportAsync(
            User.GetUserId(),
            query,
            cancellationToken);
        if (!result.IsSuccess || result.Data == null)
            return result.ToActionResult();

        return File(result.Data.Content, result.Data.ContentType, result.Data.FileName);
    }

    [HttpGet("analytics/export/pdf")]
    [HasPermission(PermissionConstants.Restaurants.ViewRevenue)]
    [Produces("application/pdf")]
    public async Task<IActionResult> ExportRevenuePdf(
        [FromQuery] RestaurantAnalyticsQueryDto query,
        CancellationToken cancellationToken)
    {
        var result = await _restaurantAnalyticsService.ExportPdfReportAsync(
            User.GetUserId(),
            query,
            cancellationToken);
        if (!result.IsSuccess || result.Data == null)
            return result.ToActionResult();

        return File(result.Data.Content, result.Data.ContentType, result.Data.FileName);
    }
}