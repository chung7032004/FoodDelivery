using FoodDelivery.Common;
using FoodDelivery.DTOs.Cart;
using FoodDelivery.DTOs.Modifier;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IModifiers;

namespace FoodDelivery.Service.Implementations;
public class CartService : ICartService
{
    private readonly ICartRepository _cartRepository;
    private readonly ICartItemRepository _cartItemRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IProductModifierResolver? _modifierResolver;

    public CartService (
        ICartRepository cartRepository,
        ICartItemRepository cartItemRepository,
        IProductRepository productRepository,
        IUnitOfWork unitOfWork,
        IProductModifierResolver? modifierResolver = null)
    {
        _cartRepository = cartRepository;
        _cartItemRepository = cartItemRepository;
        _unitOfWork = unitOfWork;
        _productRepository = productRepository;
        _modifierResolver = modifierResolver;
    } 
    public async Task<Result<PagedResponse<CartItemDto>>> GetCartAsync (Guid customerId, int page, int pageSize)
    {
        pageSize = pageSize > 100 ? 100 : pageSize < 1 ? 10 : pageSize;
        page = page < 1 ? 1 : page;
        var cart = await _cartRepository.GetCartWithItemsByCustomerIdAsync(customerId, page, pageSize);
        if(cart == null)
        {
            return HttpErrors.NotFound<PagedResponse<CartItemDto>>("CART_NOT_FOUND","Không tìm thấy giỏ hàng");
        }
        var items = cart.CartItems.Select(ci =>
        {
            var modifiers = ci.Modifiers
                .Where(m => m.ModifierOption != null)
                .OrderBy(m => m.ModifierOption.ModifierGroup?.DisplayOrder ?? 0)
                .ThenBy(m => m.ModifierOption.DisplayOrder)
                .Select(m => new SelectedModifierSnapshotDto
                {
                    ModifierOptionId = m.ModifierOptionId,
                    GroupName = m.ModifierOption.ModifierGroup?.Name ?? string.Empty,
                    OptionName = m.ModifierOption.Name,
                    PriceDelta = m.ModifierOption.PriceDelta,
                    CostDelta = null
                })
                .ToList();
            var modifierDelta = modifiers.Sum(m => m.PriceDelta);

            return new CartItemDto
            {
                Id = ci.Id,
                ProductId = ci.Product.Id,
                ProductName = ci.Product.Name,

                CategoryId = ci.Product.Category.Id,
                CategoryName = ci.Product.Category.Name,

                Quantity = ci.Quantity,
                BasePrice = ci.Product.Price,
                Price = ci.Product.Price + modifierDelta,
                ModifierSignature = ci.ModifierSignature,
                Modifiers = modifiers,
                ImageUrl = ci.Product.ProductImages.FirstOrDefault(pi => pi.IsMain)?.ImageUrl ?? string.Empty,
                RestaurantId = ci.RestaurantId,
                AddedAt = ci.AddedAt,
                UpdatedAt = ci.UpdatedAt
            };
        }).ToList();
        var totalItems = await _cartItemRepository.CountByCustomerIdAsync(customerId);
        var responseMeta = new PaginationMeta(
            Page:page,
            PageSize : items.Count,
            TotalCount : totalItems,
            TotalPages : (int)Math.Ceiling((double)totalItems/pageSize)
        );
        var response = new PagedResponse<CartItemDto>(
            Meta : responseMeta,
            Data : items
        );
        return Result<PagedResponse<CartItemDto>>.Success(response);
    }
    public async Task<Result> AddCartItemAsync (Guid customerId, CartItemRequest cartItemRequest)
    {   
        if(cartItemRequest.Quantity <= 0)
        {
            return HttpErrors.BadRequest("INVALID_QUANTITY","Số lượng phải lớn hơn 0");
        }
        var product = await _productRepository.GetByIdAsync(cartItemRequest.ProductId);

        if (product == null)
        {
            return HttpErrors.NotFound("PRODUCT_NOT_FOUND", "Sản phẩm không tồn tại");
        }

        if (!product.IsAvailable)
        {
            return HttpErrors.BadRequest("PRODUCT_UNAVAILABLE", "Món ăn hiện không khả dụng");
        }

        string modifierSignature = string.Empty;
        IReadOnlyList<ModifierOption> selectedOptions = Array.Empty<ModifierOption>();
        if (_modifierResolver is not null)
        {
            var resolved = await _modifierResolver.ResolveAndPriceAsync(product, cartItemRequest.ModifierOptionIds);
            if (!resolved.IsSuccess || resolved.Data is null)
            {
                return Result.Failure(
                    resolved.ErrorCode ?? "MODIFIER_INVALID",
                    resolved.Message ?? "Tùy chọn món không hợp lệ.",
                    resolved.StatusCode);
            }

            modifierSignature = resolved.Data.ModifierSignature;
            selectedOptions = resolved.Data.SelectedOptions;
        }

        var cart = await _cartRepository.GetByCustomerIdAsync(customerId);
        if(cart == null)
        {
            cart = new Cart
            {
                CustomerId = customerId,
                CreatedAt = DateTime.UtcNow
            };
            await _cartRepository.AddAsync(cart);
        }
        var cartItem = await _cartItemRepository.GetByCartProductAndSignatureAsync(
            cart.Id,
            cartItemRequest.ProductId,
            modifierSignature);
        if(cartItem != null)
        {
            cartItem.Quantity += cartItemRequest.Quantity;
            cartItem.UpdatedAt = DateTime.UtcNow;
            await _cartItemRepository.UpdateAsync(cartItem);
        }
        else
        {
            cartItem = new CartItem
            {
                AddedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow,
                CartId = cart.Id,
                ProductId = cartItemRequest.ProductId,
                Quantity = cartItemRequest.Quantity,
                RestaurantId = product.RestaurantId,
                ModifierSignature = modifierSignature
            };
            foreach (var option in selectedOptions)
            {
                cartItem.Modifiers.Add(new CartItemModifier
                {
                    CartItemId = cartItem.Id,
                    ModifierOptionId = option.Id
                });
            }
            await _cartItemRepository.AddAsync(cartItem);
        }
        
        await _unitOfWork.SaveChangesAsync();
        return Result.Success();
    }
    public async Task<Result> UpdateQuantityCartItemAsync(Guid customerId,Guid productId,int quantity)
    {
        if(quantity <= 0)
        {
            return HttpErrors.BadRequest("INVALID_QUANTITY","Số lượng phải lớn hơn 0");
        }

        var cart = await _cartRepository.GetByCustomerIdAsync(customerId);
        if(cart == null)
        {
            return HttpErrors.NotFound("CART_NOT_FOUND","Không tìm thấy giỏ hàng");
        }

        var cartItem = await _cartItemRepository.GetByIdAndCustomerIdAsync(productId, customerId)
            ?? await _cartItemRepository.GetByCartIdAndProductIdAsync(cart.Id, productId);
        if(cartItem == null)
        {
            return HttpErrors.NotFound("CART_ITEM_NOT_FOUND","Món ăn không tồn tại trong giỏ hàng");
        }

        var product = await _productRepository.GetByIdAsync(cartItem.ProductId);
        if (product == null)
        {
            return HttpErrors.NotFound("PRODUCT_NOT_FOUND", "Sản phẩm không tồn tại");
        }
        if (!product.IsAvailable)
        {
            return HttpErrors.BadRequest("PRODUCT_UNAVAILABLE", "Món ăn hiện không khả dụng");
        }
        
        cartItem.Quantity = quantity;
        cartItem.UpdatedAt = DateTime.UtcNow;
        await _cartItemRepository.UpdateAsync(cartItem);
        await _unitOfWork.SaveChangesAsync();
        return Result.Success();
    }
    public async Task<Result> DeleteCartItemAsync(Guid customerId,Guid productId)
    {
        var cart = await _cartRepository.GetByCustomerIdAsync(customerId);
        if(cart == null)
        {
            return HttpErrors.NotFound("CART_NOT_FOUND","Không tìm thấy giỏ hàng");
        }

        var cartItem = await _cartItemRepository.GetByIdAndCustomerIdAsync(productId, customerId)
            ?? await _cartItemRepository.GetByCartIdAndProductIdAsync(cart.Id, productId);
        if(cartItem == null)
        {
            return HttpErrors.NotFound("CART_ITEM_NOT_FOUND","Món ăn không tồn tại trong giỏ hàng");
        }
        await _cartItemRepository.DeleteAsync(cartItem);
        await _unitOfWork.SaveChangesAsync();
        return Result.Success();
    }
    public async Task<Result> DeleteCartItemRangeAsync(Guid customerId,IEnumerable<Guid> productIds)
    {
        if (productIds == null || !productIds.Any())
        {
            return HttpErrors.BadRequest(
                "EMPTY_PRODUCT_IDS",
                "Danh sách sản phẩm cần xóa trống"
            );
        }

        var cart = await _cartRepository.GetByCustomerIdAsync(customerId);
        if (cart == null)
        {
            return HttpErrors.NotFound(
                "CART_NOT_FOUND",
                "Không tìm thấy giỏ hàng"
            );
        }

        var cartItems = await _cartItemRepository.GetByCartIdAsync(cart.Id);
        var itemsToDelete = cartItems
            .Where(ci => productIds.Contains(ci.ProductId))
            .ToList();

        if (!itemsToDelete.Any())
        {
            return HttpErrors.NotFound(
                "CART_ITEM_NOT_FOUND",
                "Không có món nào hợp lệ để xóa"
            );
        }
        await _cartItemRepository.DeleteRangeAsync(itemsToDelete);
        await _unitOfWork.SaveChangesAsync();
        return Result.Success();
    }
    public async Task<Result> DeleteCartAsync(Guid customerId)
    {
        var cart = await _cartRepository.GetByCustomerIdAsync(customerId);
        if (cart == null)
        {
            return Result.Failure(
                "CART_NOT_FOUND",
                "Không tìm thấy giỏ hàng"
            );
        }

        var cartItems = await _cartItemRepository.GetByCartIdAsync(cart.Id);
        if (!cartItems.Any())
        {
           return Result.Success(); 
        }
        await _cartItemRepository.DeleteRangeAsync(cartItems);
        await _unitOfWork.SaveChangesAsync();
        return Result.Success();
    }
}