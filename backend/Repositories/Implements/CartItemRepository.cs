using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implementations;
public class CartItemRepository : ICartItemRepository
{
    private readonly FoodContext _context;
    public CartItemRepository (FoodContext context)
    {
        _context = context;
    }
    public async Task<CartItem?> GetByIdAsync(Guid id)
    {
        return await _context.CartItems.FindAsync(id);
    }
    public async Task<CartItem?> GetByIdAndCustomerIdAsync(Guid cartItemId, Guid customerId)
    {
        return await _context.CartItems
            .Include(ci => ci.Product)
            .Include(ci => ci.Modifiers)
                .ThenInclude(m => m.ModifierOption)
                    .ThenInclude(o => o.ModifierGroup)
            .FirstOrDefaultAsync(ci => ci.Id == cartItemId && ci.Cart.CustomerId == customerId);
    }
    public async Task<CartItem?> GetByCartIdAndProductIdAsync(Guid cartId, Guid productId)
    {
        return await _context.CartItems.FirstOrDefaultAsync(ci=> ci.CartId == cartId && ci.ProductId == productId);
    }
    public async Task<CartItem?> GetByCartProductAndSignatureAsync(Guid cartId, Guid productId, string modifierSignature)
    {
        var sig = modifierSignature ?? string.Empty;
        return await _context.CartItems
            .Include(ci => ci.Modifiers)
            .FirstOrDefaultAsync(ci =>
                ci.CartId == cartId &&
                ci.ProductId == productId &&
                ci.ModifierSignature == sig);
    }
    public async Task<List<CartItem>> GetByCartIdAsync(Guid cartId)
    {
        return await _context.CartItems.AsNoTracking()
            .Include(ci=>ci.Product)
            .Include(ci => ci.Modifiers)
                .ThenInclude(m => m.ModifierOption)
                    .ThenInclude(o => o.ModifierGroup)
            .Where(ci=>ci.CartId==cartId)
            .ToListAsync();
    }
    public async Task<List<CartItem>> GetByIdsAsync(Guid customerId,List<Guid> ids)
    {
        return await _context.CartItems
            .Include(ci=>ci.Product)
                .ThenInclude(p => p.ProductImages)
            .Include(ci=>ci.Cart)
            .Include(ci => ci.Modifiers)
                .ThenInclude(m => m.ModifierOption)
                    .ThenInclude(o => o.ModifierGroup)
            .Where(ci=>
                ids.Contains(ci.Id)&&
                ci.Cart.CustomerId == customerId
            )
            .ToListAsync();
    }
    public async Task AddAsync(CartItem item)
    {
        await _context.CartItems.AddAsync(item);
    }
    public async Task UpdateAsync(CartItem item)
    {
        _context.CartItems.Update(item);
        await Task.CompletedTask;
    }
    public async  Task DeleteAsync(CartItem item)
    {
        _context.CartItems.Remove(item);
        await Task.CompletedTask;
    }
    public async Task DeleteRangeAsync(IEnumerable<CartItem> items)
    {
        _context.CartItems.RemoveRange(items);
        await Task.CompletedTask;
    }
    public async Task<int> CountByCustomerIdAsync(Guid customerId)
    {
        return await _context.CartItems
            .Where(ci => ci.Cart.CustomerId == customerId)
            .CountAsync();
    }
}