using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace FoodDelivery.Repositories.Implementations;
public class CartRepository : ICartRepository
{
    private readonly FoodContext _context;
    public CartRepository(FoodContext context)
    {
        _context = context;
    }
    public async Task<Cart?> GetByCustomerIdAsync(Guid customerId)
    {
        return await _context.Carts
            .FirstOrDefaultAsync(c=>c.CustomerId == customerId);
    }
    public async Task<Cart?> GetCartWithItemsByCustomerIdAsync(Guid customerId,int page,int pageSize)
    {
        var cart = await _context.Carts
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CustomerId == customerId);
        if (cart == null)
            return null;

        var items = await _context.CartItems
            .AsNoTracking()
            .Where(ci => ci.CartId == cart.Id)
            .Include(ci => ci.Product)
                .ThenInclude(p => p.Category)
            .Include(ci => ci.Product)
                .ThenInclude(p => p.ProductImages)
            .Include(ci => ci.Restaurant)
            .Include(ci => ci.Modifiers)
                .ThenInclude(m => m.ModifierOption)
                    .ThenInclude(o => o.ModifierGroup)
            .OrderBy(ci => ci.AddedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        cart.CartItems = items;
        return cart;
    }
    public async Task<Cart?> GetByIdAsync(Guid cartId)
    {
        return await _context.Carts.FindAsync(cartId);
    }
    public async Task AddAsync (Cart cart)
    {
        await _context.Carts.AddAsync(cart);
    }
    public Task UpdateAsync (Cart cart)
    {
        _context.Carts.Update(cart);
        return Task.CompletedTask;
    }
    public Task DeleteAsync (Cart cart)
    {
        _context.Carts.Remove(cart);
        return Task.CompletedTask;
    }
}