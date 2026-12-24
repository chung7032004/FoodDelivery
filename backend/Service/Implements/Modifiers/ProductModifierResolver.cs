using FoodDelivery.Common;
using FoodDelivery.DTOs.Modifier;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces.IModifiers;

namespace FoodDelivery.Service.Implements.Modifiers;

public sealed class ProductModifierResolver : IProductModifierResolver
{
    private readonly IModifierRepository _modifierRepository;
    private readonly IModifierValidationChain _validationChain;
    private readonly IProductPriceCalculator _priceCalculator;

    public ProductModifierResolver(
        IModifierRepository modifierRepository,
        IModifierValidationChain validationChain,
        IProductPriceCalculator priceCalculator)
    {
        _modifierRepository = modifierRepository;
        _validationChain = validationChain;
        _priceCalculator = priceCalculator;
    }

    public async Task<Result<ResolvedProductModifiersResult>> ResolveAndPriceAsync(
        Product product,
        IEnumerable<Guid>? selectedOptionIds,
        CancellationToken ct = default)
    {
        var attachedGroups = await _modifierRepository.GetActiveGroupsForProductAsync(product.Id, ct);

        var validation = await _validationChain.ValidateAsync(
            product,
            attachedGroups,
            selectedOptionIds,
            ct);

        if (!validation.IsSuccess || validation.Data is null)
        {
            return Result<ResolvedProductModifiersResult>.Failure(
                validation.ErrorCode ?? "MODIFIER_INVALID",
                validation.Message ?? "Tùy chọn món không hợp lệ.",
                validation.StatusCode);
        }

        var resolved = _priceCalculator.Calculate(product, validation.Data);
        return Result<ResolvedProductModifiersResult>.Success(resolved);
    }
}
