using FoodDelivery.Common;
using FoodDelivery.DTOs.Cart;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;

namespace FoodDelivery.Service.Implementations;
public class CartService : ICartService
{
    private readonly ICartRepository _cartRepository;
    private readonly ICartItemRepository _cartItemRepository;
    private readonly IProductRepository _productRepository;
    private readonly IUnitOfWork _unitOfWork;

    public CartService (ICartRepository cartRepository, ICartItemRepository cartItemRepository ,IProductRepository productRepository, IUnitOfWork unitOfWork)
    {
        _cartRepository = cartRepository;
        _cartItemRepository = cartItemRepository;
        _unitOfWork = unitOfWork;
        _productRepository = productRepository;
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
        var items = cart.CartItems.Select(ci => new CartItemDto
        {
            Id = ci.Id,
            ProductId = ci.Product.Id,
            ProductName = ci.Product.Name,

            CategoryId = ci.Product.Category.Id,
            CategoryName = ci.Product.Category.Name,

            Quantity = ci.Quantity,
            Price = ci.Product.Price,
            ImageUrl = ci.Product.ProductImages.FirstOrDefault(pi => pi.IsMain)?.ImageUrl ?? string.Empty,
            RestaurantId = ci.RestaurantId,
            AddedAt = ci.AddedAt,
            UpdatedAt = ci.UpdatedAt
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
        var cartItem = await _cartItemRepository.GetByCartIdAndProductIdAsync(cart.Id, cartItemRequest.ProductId);
        if(cartItem != null)
        {
            cartItem.Quantity +=cartItemRequest.Quantity;
            cartItem.UpdatedAt = DateTime.UtcNow;
            await _cartItemRepository.UpdateAsync(cartItem);
        }
        else
        {
            cartItem = new CartItem
            {
                AddedAt = DateTime.UtcNow,
                CartId = cart.Id,
                ProductId = cartItemRequest.ProductId,
                Quantity = cartItemRequest.Quantity,
                RestaurantId = product.RestaurantId,
            };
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

        var product = await _productRepository.GetByIdAsync(productId);
        if (product == null)
        {
            return HttpErrors.NotFound("PRODUCT_NOT_FOUND", "Sản phẩm không tồn tại");
        }
        if (!product.IsAvailable)
        {
            return HttpErrors.BadRequest("PRODUCT_UNAVAILABLE", "Món ăn hiện không khả dụng");
        }   

        var cartItem = await _cartItemRepository.GetByCartIdAndProductIdAsync(cart.Id,productId);
        if(cartItem == null)
        {
            return HttpErrors.NotFound("CART_ITEM_NOT_FOUND","Món ăn không tồn tại trong giỏ hàng");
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

        var cartItem = await _cartItemRepository.GetByCartIdAndProductIdAsync(cart.Id,productId);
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