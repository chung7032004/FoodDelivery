using FoodDelivery.DTOs.Modifier;
using FoodDelivery.Extensions;
using FoodDelivery.Service.Interfaces.IModifiers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PermissionConstants = FoodDelivery.Constants.Permissions;

namespace FoodDelivery.Controllers;

[ApiController]
[Route("api/modifiers")]
public sealed class ModifierController : ControllerBase
{
    private readonly IModifierManagementService _modifierService;

    public ModifierController(IModifierManagementService modifierService)
    {
        _modifierService = modifierService;
    }

    [AllowAnonymous]
    [HttpGet("product/{productId:guid}")]
    public async Task<IActionResult> GetPublicProductModifiers(Guid productId, CancellationToken ct)
    {
        var result = await _modifierService.GetPublicModifiersForProductAsync(productId, ct);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Products.View)]
    [HttpGet("restaurant")]
    public async Task<IActionResult> GetRestaurantGroups(CancellationToken ct)
    {
        var result = await _modifierService.GetRestaurantGroupsAsync(User.GetUserId(), ct);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Products.Create)]
    [HttpPost("groups")]
    public async Task<IActionResult> CreateGroup([FromBody] SaveModifierGroupRequest request, CancellationToken ct)
    {
        var result = await _modifierService.CreateGroupAsync(User.GetUserId(), request, ct);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Products.Edit)]
    [HttpPut("groups/{groupId:guid}")]
    public async Task<IActionResult> UpdateGroup(
        Guid groupId,
        [FromBody] SaveModifierGroupRequest request,
        CancellationToken ct)
    {
        var result = await _modifierService.UpdateGroupAsync(User.GetUserId(), groupId, request, ct);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Products.Delete)]
    [HttpDelete("groups/{groupId:guid}")]
    public async Task<IActionResult> DeleteGroup(Guid groupId, CancellationToken ct)
    {
        var result = await _modifierService.DeleteGroupAsync(User.GetUserId(), groupId, ct);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Products.ToggleAvailability)]
    [HttpPatch("options/{optionId:guid}/toggle")]
    public async Task<IActionResult> ToggleOption(Guid optionId, CancellationToken ct)
    {
        var result = await _modifierService.ToggleOptionAvailabilityAsync(User.GetUserId(), optionId, ct);
        return result.ToActionResult();
    }

    [HasPermission(PermissionConstants.Products.Edit)]
    [HttpPut("groups/{groupId:guid}/products")]
    public async Task<IActionResult> AssignProducts(
        Guid groupId,
        [FromBody] AssignModifierGroupProductsRequest request,
        CancellationToken ct)
    {
        var result = await _modifierService.AssignProductsAsync(User.GetUserId(), groupId, request, ct);
        return result.ToActionResult();
    }
}
