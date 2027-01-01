using System.Reflection;
using PermissionConstants = FoodDelivery.Constants.Permissions;
using FoodDelivery.Entities;
using Microsoft.EntityFrameworkCore;

public class FoodContext : DbContext
{
    private static readonly DateTime PermissionSeedTimestamp =
        new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public DbSet<Shipper> Shippers { get; set; }
    public DbSet<Staff> Staff { get; set; }
    public DbSet<Notification> Notifications { get; set; }
    public FoodContext(DbContextOptions<FoodContext> options ) : base(options) {}
    public DbSet<Restaurant> Restaurants{get; set;} 
    public DbSet<Address> Addresses{get;set;}
    public DbSet<Cart> Carts{get;set;}
    public DbSet<CartItem> CartItems{get;set;}
    public DbSet<Category> Categories{get;set;}
    public DbSet<Order> Orders{get;set;}
    public DbSet<OrderDetail> OrderDetails{get;set;}
    public DbSet<OrderItem> OrderItems{get;set;}
    public DbSet<OrderStatusHistory> OrderStatusHistories{get;set;}
    public DbSet<Product> Products{get;set;}
    public DbSet<RefreshToken> RefreshTokens{get;set;}
    public DbSet<Review> Reviews{get;set;}
    public DbSet<Role> Roles{get;set;}
    public DbSet<User> Users{get;set;}
    public DbSet<UserRole> UserRoles{get;set;}
    public DbSet<PasswordResetOtp> PasswordResetOtp{get; set;}
    public DbSet<Permission> Permissions { get; set; }
    public DbSet<RolePermission> RolePermissions { get; set; }
    public DbSet<ProductImage> ProductImages { get; set; }
    public DbSet<UserRoleRestriction> UserRoleRestrictions { get; set; }
    public DbSet<UserRoleAppeal> UserRoleAppeals { get; set; }
    public DbSet<Wallet> Wallets { get; set; }
    public DbSet<WalletTransaction> WalletTransactions { get; set; }
    public DbSet<WalletTopUp> WalletTopUps { get; set; }
    public DbSet<WithdrawalRequest> WithdrawalRequests { get; set; }
    public DbSet<PlatformWallet> PlatformWallets { get; set; }
    public DbSet<PlatformTransaction> PlatformTransactions { get; set; }
    public DbSet<OrderSettlement> OrderSettlements { get; set; }
    public DbSet<Voucher> Vouchers { get; set; }
    public DbSet<VoucherUsage> VoucherUsages { get; set; }
    public DbSet<OrderDispatchRejection> OrderDispatchRejections { get; set; }
    public DbSet<OrderChatMessage> OrderChatMessages { get; set; }
    public DbSet<ModifierGroup> ModifierGroups { get; set; }
    public DbSet<ModifierOption> ModifierOptions { get; set; }
    public DbSet<ProductModifierGroup> ProductModifierGroups { get; set; }
    public DbSet<CartItemModifier> CartItemModifiers { get; set; }
    public DbSet<OrderItemModifier> OrderItemModifiers { get; set; }
    public DbSet<IdempotencyRecord> IdempotencyRecords { get; set; }
    public override async Task<int> SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        BumpOrderDetailVersions();
        return await base.SaveChangesAsync(cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        BumpOrderDetailVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    private void BumpOrderDetailVersions()
    {
        foreach (var entry in ChangeTracker.Entries<OrderDetail>()
                     .Where(entry => entry.State == EntityState.Modified))
        {
            var version = entry.Property(orderDetail => orderDetail.RowVersion);
            version.CurrentValue = version.OriginalValue + 1;
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Role>().HasData(
            new Role { Id = Guid.Parse("11111111-1111-1111-1111-111111111111"), Name = "Admin"},
            new Role { Id = Guid.Parse("22222222-2222-2222-2222-222222222222"), Name = "RestaurantOwner" },
            new Role { Id = Guid.Parse("33333333-3333-3333-3333-333333333333"), Name = "RestaurantStaff" },
            new Role { Id = Guid.Parse("44444444-4444-4444-4444-444444444444"), Name = "Shipper" },
            new Role { Id = Guid.Parse("55555555-5555-5555-5555-555555555555"), Name = "Customer" }
        );
        
        var permissions = typeof(PermissionConstants)
        .GetNestedTypes()
        .SelectMany(c => c.GetFields(BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy))
        .Where(f => f.IsLiteral && !f.IsInitOnly)
        .Select(f => new Permission
        {
            Id = PermissionIdGenerator.Generate(f.GetRawConstantValue()?.ToString() ?? string.Empty),
            Name = f.GetRawConstantValue()?.ToString() ?? string.Empty,
            Description = $"Quyền cho {f.ReflectedType?.Name ?? "UnknownClass"} - {f.Name}",
            CreatedAt = PermissionSeedTimestamp,
            UpdatedAt = PermissionSeedTimestamp
        })
        .DistinctBy(p=> p.Name) // loại bỏ trùng lặp nếu có
        .ToList();

        modelBuilder.Entity<Permission>().HasData(permissions);
        modelBuilder.Entity<User>()
            .HasIndex(u=>u.Email)
            .IsUnique();
        modelBuilder.Entity<IdempotencyRecord>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.IdempotencyKey).HasMaxLength(128).IsRequired();
            entity.Property(r => r.Endpoint).HasMaxLength(120).IsRequired();
            entity.Property(r => r.RequestHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(r => new { r.UserId, r.IdempotencyKey }).IsUnique();
            entity.HasIndex(r => r.ExpiresAt);
        });
        modelBuilder.Entity<UserRole>()
            .HasKey(ur=>new {ur.UserId, ur.RoleId});
        modelBuilder.Entity<UserRole>()
            .HasOne(ur => ur.User)
            .WithMany(u => u.UserRoles)
            .HasForeignKey(ur => ur.UserId);
        modelBuilder.Entity<UserRole>()
            .HasOne(ur=>ur.Role)
            .WithMany(r=>r.UserRoles)
            .HasForeignKey(ur=>ur.RoleId);
        modelBuilder.Entity<UserRoleRestriction>(entity =>
        {
            entity.HasOne(restriction => restriction.User)
                .WithMany()
                .HasForeignKey(restriction => restriction.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(restriction => restriction.Role)
                .WithMany()
                .HasForeignKey(restriction => restriction.RoleId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(restriction => restriction.Reason).HasMaxLength(500);
            entity.HasIndex(restriction => new { restriction.UserId, restriction.RoleId })
                .HasFilter("\"IsActive\" = TRUE");
        });
        modelBuilder.Entity<UserRoleAppeal>(entity =>
        {
            entity.HasOne(appeal => appeal.Restriction)
                .WithMany(restriction => restriction.Appeals)
                .HasForeignKey(appeal => appeal.RestrictionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Property(appeal => appeal.Reason).HasMaxLength(1000);
            entity.Property(appeal => appeal.AdminResponse).HasMaxLength(500);
            entity.Property(appeal => appeal.Status).HasConversion<int>();
            entity.HasIndex(appeal => new { appeal.Status, appeal.SubmittedAt });
        });
        modelBuilder.Entity<RefreshToken>()
            .HasOne(rf=>rf.User)
            .WithMany(u=>u.RefreshTokens)
            .HasForeignKey(rt=>rt.UserId);  
        modelBuilder.Entity<PasswordResetOtp>()
            .HasOne(pr=>pr.User)
            .WithMany(u=>u.PasswordResetOtps)
            .HasForeignKey(pr=>pr.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<PasswordResetOtp>()
            .HasIndex(x => x.UserId);
        modelBuilder.Entity<PasswordResetOtp>()
            .HasIndex(x => x.ExpiresAt);
        
        modelBuilder.Entity<User>()
            .HasOne(u=>u.Cart)
            .WithOne(c=>c.Customer)
            .HasForeignKey<Cart>(c=>c.CustomerId);

        modelBuilder.Entity<Review>()
            .HasOne(r=>r.Customer)
            .WithMany(u=>u.Reviews)
            .HasForeignKey(r=>r.CustomerId);
        modelBuilder.Entity<Order>()
            .HasIndex(o => o.OrderCode)
            .IsUnique();
        modelBuilder.Entity<Order>()
            .Property(o => o.PlatformFee)
            .HasPrecision(18, 2);
        modelBuilder.Entity<OrderItem>()
            .HasOne(o=>o.Review)
            .WithOne(r=>r.OrderItem)
            .HasForeignKey<Review>(r=>r.OrderItemId);

        modelBuilder.Entity<OrderItem>()
            .HasOne(oi=>oi.Order)
            .WithMany(o=>o.OrderItems)
            .HasForeignKey(oi=>oi.OrderId);

        modelBuilder.Entity<Order>()
            .HasOne(o=>o.Customer)
            .WithMany(u=>u.Orders)
            .HasForeignKey(o=>o.CustomerId);
        
        modelBuilder.Entity<Address>()
            .HasOne(a=>a.User)
            .WithMany(u=>u.Addresses)
            .HasForeignKey(a=>a.UserId);

        modelBuilder.Entity<CartItem>(entity =>
        {
            entity.Property(ci => ci.ModifierSignature)
                .HasMaxLength(1000)
                .HasDefaultValue(string.Empty);
            entity.HasIndex(ci => new { ci.CartId, ci.ProductId, ci.ModifierSignature })
                .IsUnique(); // cùng 1 sản phẩm nhưng khác topping/size sẽ là các dòng riêng trong giỏ
            entity.HasOne(ci => ci.Cart)
                .WithMany(c => c.CartItems)
                .HasForeignKey(ci => ci.CartId);
            entity.HasOne(ci => ci.Product)
                .WithMany(p => p.CartItems)
                .HasForeignKey(ci => ci.ProductId);
        });

        modelBuilder.Entity<ModifierGroup>(entity =>
        {
            entity.Property(g => g.Name).HasMaxLength(120);
            entity.Property(g => g.Description).HasMaxLength(300);
            entity.Property(g => g.SelectionType).HasConversion<int>();
            entity.HasOne(g => g.Restaurant)
                .WithMany(r => r.ModifierGroups)
                .HasForeignKey(g => g.RestaurantId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(g => new { g.RestaurantId, g.DisplayOrder });
        });

        modelBuilder.Entity<ModifierOption>(entity =>
        {
            entity.Property(o => o.Name).HasMaxLength(120);
            entity.Property(o => o.PriceDelta).HasPrecision(18, 2);
            entity.Property(o => o.CostDelta).HasPrecision(18, 2);
            entity.HasOne(o => o.ModifierGroup)
                .WithMany(g => g.Options)
                .HasForeignKey(o => o.ModifierGroupId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(o => new { o.ModifierGroupId, o.DisplayOrder });
        });

        modelBuilder.Entity<ProductModifierGroup>(entity =>
        {
            entity.HasKey(pmg => new { pmg.ProductId, pmg.ModifierGroupId });
            entity.HasOne(pmg => pmg.Product)
                .WithMany(p => p.ProductModifierGroups)
                .HasForeignKey(pmg => pmg.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(pmg => pmg.ModifierGroup)
                .WithMany(g => g.ProductModifierGroups)
                .HasForeignKey(pmg => pmg.ModifierGroupId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CartItemModifier>(entity =>
        {
            entity.HasOne(cm => cm.CartItem)
                .WithMany(ci => ci.Modifiers)
                .HasForeignKey(cm => cm.CartItemId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(cm => cm.ModifierOption)
                .WithMany()
                .HasForeignKey(cm => cm.ModifierOptionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(cm => new { cm.CartItemId, cm.ModifierOptionId }).IsUnique();
        });

        modelBuilder.Entity<OrderItemModifier>(entity =>
        {
            entity.Property(om => om.GroupNameSnapshot).HasMaxLength(120);
            entity.Property(om => om.OptionNameSnapshot).HasMaxLength(120);
            entity.Property(om => om.PriceDeltaSnapshot).HasPrecision(18, 2);
            entity.Property(om => om.CostDeltaSnapshot).HasPrecision(18, 2);
            entity.HasOne(om => om.OrderItem)
                .WithMany(oi => oi.Modifiers)
                .HasForeignKey(om => om.OrderItemId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(om => om.OrderItemId);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.Property(p => p.SearchText)
                .HasMaxLength(1200)
                .HasDefaultValue(string.Empty);
            entity.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId);
        });

        modelBuilder.Entity<Review>()
            .HasOne(r=>r.Product)
            .WithMany(p=>p.Reviews)
            .HasForeignKey(r=>r.ProductId);
        modelBuilder.Entity<OrderStatusHistory>()
            .HasOne(osh=>osh.ChangeByUser)
            .WithMany(u=>u.OrderStatusHistories)
            .HasForeignKey(osh=>osh.ChangeByUserId)
            .OnDelete(DeleteBehavior.Restrict);
        
        modelBuilder.Entity<Category>(entity =>
        {
        entity.Property(e => e.CreatedAt)
              .HasColumnType("timestamptz")
              .HasDefaultValueSql("now()");

        entity.Property(e => e.UpdatedAt)
              .HasColumnType("timestamptz");
        });
        modelBuilder.Entity<Shipper>()
            .HasOne(s => s.User)
            .WithOne(u => u.Shipper)
            .HasForeignKey<Shipper>(s => s.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Wallet>(entity =>
        {
            entity.HasOne(wallet => wallet.User)
                .WithOne(user => user.Wallet)
                .HasForeignKey<Wallet>(wallet => wallet.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(wallet => wallet.UserId).IsUnique();
            entity.Property(wallet => wallet.Balance).HasPrecision(18, 2);
            entity.Property(wallet => wallet.RowVersion).IsConcurrencyToken();
        });

        modelBuilder.Entity<WalletTransaction>(entity =>
        {
            entity.HasOne(transaction => transaction.Wallet)
                .WithMany(wallet => wallet.Transactions)
                .HasForeignKey(transaction => transaction.WalletId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Order>()
                .WithMany()
                .HasForeignKey(transaction => transaction.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(transaction => transaction.Type).HasConversion<int>();
            entity.Property(transaction => transaction.Amount).HasPrecision(18, 2);
            entity.Property(transaction => transaction.BalanceAfter).HasPrecision(18, 2);
            entity.Property(transaction => transaction.Description).HasMaxLength(500);
            entity.HasIndex(transaction => new { transaction.WalletId, transaction.CreatedAt });
            entity.HasIndex(transaction => new { transaction.OrderId, transaction.Type })
                .IsUnique()
                .HasFilter("\"OrderId\" IS NOT NULL AND \"Type\" = 0");
        });

        modelBuilder.Entity<PlatformWallet>(entity =>
        {
            entity.Property(w => w.Code).HasMaxLength(64);
            entity.HasIndex(w => w.Code).IsUnique();
            entity.Property(w => w.Balance).HasPrecision(18, 2);
            entity.Property(w => w.TotalRestaurantCommission).HasPrecision(18, 2);
            entity.Property(w => w.TotalShipperCommission).HasPrecision(18, 2);
            entity.Property(w => w.TotalPlatformFee).HasPrecision(18, 2);
            entity.Property(w => w.TotalVoucherSubsidy).HasPrecision(18, 2);
            entity.Property(w => w.TotalWithdrawn).HasPrecision(18, 2);
            entity.Property(w => w.RestaurantCommissionRate).HasPrecision(5, 4);
            entity.Property(w => w.ShipperCommissionRate).HasPrecision(5, 4);
            entity.Property(w => w.PlatformFeePerOrder).HasPrecision(18, 2);
            entity.Property(w => w.ShipperCodCreditLimit).HasPrecision(18, 2);
            entity.Property(w => w.RowVersion).IsConcurrencyToken();
            entity.HasData(new PlatformWallet
            {
                Id = PlatformWallet.SystemWalletId,
                Code = PlatformWallet.SystemWalletCode,
                Balance = 0m,
                TotalRestaurantCommission = 0m,
                TotalShipperCommission = 0m,
                TotalPlatformFee = 0m,
                TotalVoucherSubsidy = 0m,
                TotalWithdrawn = 0m,
                RestaurantCommissionRate = 0.20m,
                ShipperCommissionRate = 0.20m,
                PlatformFeePerOrder = 3000m,
                ShipperCodCreditLimit = 200_000m,
                UpdatedAt = PermissionSeedTimestamp,
                UpdatedByAdminId = null,
                RowVersion = 0
            });
        });

        modelBuilder.Entity<PlatformTransaction>(entity =>
        {
            entity.HasOne(t => t.PlatformWallet)
                .WithMany(w => w.Transactions)
                .HasForeignKey(t => t.PlatformWalletId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(t => t.Order)
                .WithMany()
                .HasForeignKey(t => t.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(t => t.PerformedByAdmin)
                .WithMany()
                .HasForeignKey(t => t.PerformedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Property(t => t.Type).HasConversion<int>();
            entity.Property(t => t.OrderCode).HasMaxLength(64);
            entity.Property(t => t.Amount).HasPrecision(18, 2);
            entity.Property(t => t.BalanceAfter).HasPrecision(18, 2);
            entity.Property(t => t.Description).HasMaxLength(500);
            entity.HasIndex(t => new { t.PlatformWalletId, t.CreatedAt });
            entity.HasIndex(t => t.OrderId);
        });

        modelBuilder.Entity<OrderSettlement>(entity =>
        {
            entity.HasOne(s => s.Order)
                .WithOne()
                .HasForeignKey<OrderSettlement>(s => s.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(s => s.OrderId).IsUnique();
            entity.HasIndex(s => s.SettledAt);
            entity.Property(s => s.OrderCode).HasMaxLength(64);
            entity.Property(s => s.PaymentMethod).HasConversion<int>();
            entity.Property(s => s.OrderSubtotal).HasPrecision(18, 2);
            entity.Property(s => s.ShippingFee).HasPrecision(18, 2);
            entity.Property(s => s.PlatformFee).HasPrecision(18, 2);
            entity.Property(s => s.VoucherDiscountTotal).HasPrecision(18, 2);
            entity.Property(s => s.PlatformVoucherSubsidy).HasPrecision(18, 2);
            entity.Property(s => s.RestaurantCommissionRate).HasPrecision(5, 4);
            entity.Property(s => s.ShipperCommissionRate).HasPrecision(5, 4);
            entity.Property(s => s.RestaurantCommissionAmount).HasPrecision(18, 2);
            entity.Property(s => s.ShipperCommissionAmount).HasPrecision(18, 2);
            entity.Property(s => s.RestaurantNetPayout).HasPrecision(18, 2);
            entity.Property(s => s.ShipperNetPayout).HasPrecision(18, 2);
            entity.Property(s => s.PlatformNetRevenue).HasPrecision(18, 2);
            entity.Property(s => s.ShipperCodDeductionAmount).HasPrecision(18, 2);
        });

        modelBuilder.Entity<WalletTopUp>(entity =>
        {
            entity.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(t => t.ReviewedByAdmin)
                .WithMany()
                .HasForeignKey(t => t.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(t => t.ReferenceCode).IsUnique();
            entity.HasIndex(t => new { t.UserId, t.CreatedAt });
            entity.HasIndex(t => new { t.Status, t.CreatedAt });
            entity.Property(t => t.ReferenceCode).HasMaxLength(64);
            entity.Property(t => t.Amount).HasPrecision(18, 2);
            entity.Property(t => t.Method).HasConversion<int>();
            entity.Property(t => t.Status).HasConversion<int>();
            entity.Property(t => t.Note).HasMaxLength(300);
            entity.Property(t => t.GatewayTransactionNo).HasMaxLength(120);
        });

        modelBuilder.Entity<WithdrawalRequest>(entity =>
        {
            entity.HasOne(w => w.User)
                .WithMany()
                .HasForeignKey(w => w.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(w => w.ReviewedByAdmin)
                .WithMany()
                .HasForeignKey(w => w.ReviewedByAdminId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(w => w.RequestCode).IsUnique();
            entity.HasIndex(w => new { w.UserId, w.CreatedAt });
            entity.HasIndex(w => new { w.Status, w.CreatedAt });
            entity.Property(w => w.RequestCode).HasMaxLength(64);
            entity.Property(w => w.Amount).HasPrecision(18, 2);
            entity.Property(w => w.BankName).HasMaxLength(120);
            entity.Property(w => w.BankAccountNumber).HasMaxLength(64);
            entity.Property(w => w.BankAccountHolder).HasMaxLength(120);
            entity.Property(w => w.Status).HasConversion<int>();
            entity.Property(w => w.UserNote).HasMaxLength(300);
            entity.Property(w => w.AdminNote).HasMaxLength(400);
            entity.Property(w => w.BankTransferReference).HasMaxLength(120);
        });

        modelBuilder.Entity<OrderDetail>(entity =>
        {
            // 1–1: Order ↔ OrderDetail
            entity.HasOne(od => od.Order)
                .WithOne(o => o.OrderDetail)
                .HasForeignKey<OrderDetail>(od => od.OrderId)
                .OnDelete(DeleteBehavior.Restrict);
            // Shipper (OrderDetail → User)
            entity.HasOne(od => od.Shipper)
                .WithMany(s=>s.Orders) 
                .HasForeignKey(od => od.ShipperId)
                .OnDelete(DeleteBehavior.Restrict);
            //  Người hủy đơn (OrderDetail → User)
            entity.HasOne(od => od.CancelledByUser)
                .WithMany() 
                .HasForeignKey(od => od.CancelledByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            // Enum → int
            entity.Property(od => od.Status)
                .HasConversion<int>();
            entity.Property(od => od.DispatchStatus)
                .HasConversion<int>();
            entity.Property(od => od.PaymentMethod)
                .HasConversion<int>();
            entity.Property(od => od.PaymentStatus)
                .HasConversion<int>();
            entity.Property(od => od.RowVersion)
                .IsConcurrencyToken();
            // Required / Optional
            entity.Property(od => od.CancelReason)
                .HasMaxLength(500);
            entity.Property(od => od.EstimatedDeliveryTime)
                .IsRequired(false);
            entity.Property(od => od.ActualDeliveryTime)
                .IsRequired(false);
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasOne(n => n.User)
                .WithMany(u => u.Notifications)
                .HasForeignKey(n => n.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.Property(n => n.Type)
                .HasConversion<int>();

            entity.Property(n => n.Title)
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(n => n.Message)
                .HasMaxLength(1000)
                .IsRequired();

            entity.Property(n => n.Link)
                .HasMaxLength(500);

            entity.HasIndex(n => new { n.UserId, n.CreatedAt })
                .IsDescending();
        });
        modelBuilder.Entity<Restaurant>()
            .HasMany(r => r.Products)
            .WithOne(p => p.Restaurant)
            .HasForeignKey(p => p.RestaurantId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Restaurant>()
            .HasMany(r => r.Categories)
            .WithOne(c => c.Restaurant)
            .HasForeignKey(c => c.RestaurantId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Restaurant>()
            .HasMany(r => r.Staff)
            .WithOne(s => s.Restaurant)
            .HasForeignKey(s => s.RestaurantId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Restaurant>()
            .HasMany(r => r.Orders)
            .WithOne(o => o.Restaurant)
            .HasForeignKey(o => o.RestaurantId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Restaurant>()
            .HasMany(r => r.Reviews)
            .WithOne(rv => rv.Restaurant)
            .HasForeignKey(rv => rv.RestaurantId)
            .OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<Restaurant>()
            .Property(restaurant => restaurant.ApplicationStatus)
            .HasConversion<int>()
            .HasDefaultValue(RestaurantApplicationStatus.Pending);
        
        modelBuilder.Entity<ProductImage>()
            .HasOne(pi => pi.Product)
            .WithMany(p=>p.ProductImages)
            .HasForeignKey(pi=>pi.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<Voucher>(entity =>
        {
            entity.HasIndex(v => v.Code).IsUnique();
            entity.HasIndex(v => new { v.Scope, v.RestaurantId, v.IsActive });
            entity.Property(v => v.Code).HasMaxLength(50).IsRequired();
            entity.Property(v => v.Title).HasMaxLength(150).IsRequired();
            entity.Property(v => v.Description).HasMaxLength(500);
            entity.Property(v => v.DiscountValue).HasPrecision(18, 2);
            entity.Property(v => v.MaxDiscountAmount).HasPrecision(18, 2);
            entity.Property(v => v.MinOrderAmount).HasPrecision(18, 2);
            entity.Property(v => v.Scope).HasConversion<int>();
            entity.Property(v => v.DiscountType).HasConversion<int>();
            entity.HasOne(v => v.Restaurant)
                .WithMany()
                .HasForeignKey(v => v.RestaurantId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(v => v.CreatedByUser)
                .WithMany()
                .HasForeignKey(v => v.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<VoucherUsage>(entity =>
        {
            entity.HasIndex(vu => new { vu.VoucherId, vu.UserId, vu.Status });
            entity.HasIndex(vu => new { vu.VoucherId, vu.OrderId }).IsUnique();
            entity.Property(vu => vu.FoodDiscountAmount).HasPrecision(18, 2);
            entity.Property(vu => vu.ShippingDiscountAmount).HasPrecision(18, 2);
            entity.Property(vu => vu.Status).HasConversion<int>();
            entity.HasOne(vu => vu.Voucher)
                .WithMany(v => v.Usages)
                .HasForeignKey(vu => vu.VoucherId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(vu => vu.User)
                .WithMany()
                .HasForeignKey(vu => vu.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(vu => vu.Order)
                .WithMany()
                .HasForeignKey(vu => vu.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.Property(o => o.FoodDiscountAmount).HasPrecision(18, 2);
            entity.Property(o => o.ShippingDiscountAmount).HasPrecision(18, 2);
            entity.Property(o => o.VoucherCode).HasMaxLength(50);
            entity.HasOne(o => o.Voucher)
                .WithMany()
                .HasForeignKey(o => o.VoucherId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OrderDetail>(entity =>
        {
            entity.HasIndex(od => new { od.Status, od.PaymentMethod, od.PaymentStatus });
            entity.HasIndex(od => new { od.DispatchStatus, od.DispatchStartedAt });
            entity.HasIndex(od => new { od.OfferedToShipperId, od.OfferExpiresAt });
            entity.HasOne(od => od.OfferedToShipper)
                .WithMany()
                .HasForeignKey(od => od.OfferedToShipperId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<OrderDispatchRejection>(entity =>
        {
            entity.HasIndex(r => new { r.OrderId, r.ShipperId });
            entity.Property(r => r.Reason).HasMaxLength(300);
            entity.HasOne(r => r.Order)
                .WithMany()
                .HasForeignKey(r => r.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.Shipper)
                .WithMany()
                .HasForeignKey(r => r.ShipperId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderChatMessage>(entity =>
        {
            entity.HasIndex(m => new { m.OrderId, m.Channel, m.SentAt });
            entity.Property(m => m.Channel).HasConversion<int>();
            entity.Property(m => m.SenderRole).HasConversion<int>();
            entity.Property(m => m.SenderDisplayName).HasMaxLength(150).IsRequired();
            entity.Property(m => m.Content).HasMaxLength(1000).IsRequired();
            entity.HasOne(m => m.Order)
                .WithMany(o => o.ChatMessages)
                .HasForeignKey(m => m.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(m => m.SenderUser)
                .WithMany()
                .HasForeignKey(m => m.SenderUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        
        modelBuilder.Entity<RolePermission>()
            .HasKey(rp =>new {rp.RoleId, rp.PermissionId});
        
        //seed role-permission
        var rolePermissions = new Dictionary<Guid, List<string>>
        {
            // Admin: Toàn quyền trên hệ thống
            [Guid.Parse("11111111-1111-1111-1111-111111111111")] = permissions.Select(p => p.Name).ToList(),
            
            // RestaurantOwner: Chủ quán
            [Guid.Parse("22222222-2222-2222-2222-222222222222")] = new List<string>
            {
                // Quản lý thực đơn
                PermissionConstants.Products.View,
                PermissionConstants.Products.Create,
                PermissionConstants.Products.Edit,
                PermissionConstants.Products.Delete,
                PermissionConstants.Products.ToggleAvailability,
                PermissionConstants.Products.ViewCostPrice,
                PermissionConstants.Products.UpdateCostPrice,

                PermissionConstants.Categories.View,
                PermissionConstants.Categories.Manage,

                // Quản lý đơn hàng
                PermissionConstants.Orders.View,
                PermissionConstants.Orders.ViewAll,
                PermissionConstants.Orders.ViewHistory,
                PermissionConstants.Orders.Create,
                PermissionConstants.Orders.Confirm,
                PermissionConstants.Orders.Cancel,
                PermissionConstants.Orders.UpdateStatus,
                PermissionConstants.Orders.AssignShipper,
                PermissionConstants.Orders.RespondToProposal,
                PermissionConstants.Orders.ConfirmOrder,
                PermissionConstants.Orders.OutOfStock,
                PermissionConstants.Orders.StartPreparing,
                PermissionConstants.Orders.MarkAsReady,
                PermissionConstants.Orders.MarkAsDelivered,
                PermissionConstants.Orders.MarkPaymentComplete,
                PermissionConstants.Orders.RetryDispatch,

                // Quản lý quán
                PermissionConstants.Restaurants.View,
                PermissionConstants.Restaurants.Apply,
                PermissionConstants.Restaurants.UpdateProfile,
                PermissionConstants.Restaurants.ManageSettings,
                PermissionConstants.Restaurants.ViewRevenue,

                // Quản lý nhân viên
                PermissionConstants.Staffs.View,
                PermissionConstants.Staffs.Create,
                PermissionConstants.Staffs.Edit,
                PermissionConstants.Staffs.Delete,

                // Quản lý khách hàng & đánh giá
                PermissionConstants.Users.View,
                PermissionConstants.Users.ManageReviews,
                PermissionConstants.Review.View,
                PermissionConstants.Review.Manage,

                // Quản lý tài khoản
                PermissionConstants.Accounts.View,
                PermissionConstants.Accounts.ViewOwn,
                PermissionConstants.Accounts.UpdateOwn,
                PermissionConstants.Accounts.ChangePassword,

                // Xem địa chỉ giao hàng
                PermissionConstants.Address.View,

                // Voucher, Ví, Thông báo & Chat đơn hàng
                PermissionConstants.Vouchers.Apply,
                PermissionConstants.Vouchers.ViewRestaurant,
                PermissionConstants.Vouchers.ManageRestaurant,
                PermissionConstants.Wallet.View,
                PermissionConstants.Notifications.View,
                PermissionConstants.Notifications.MarkAsRead,
                PermissionConstants.Notifications.Delete,
                PermissionConstants.Chat.View,
                PermissionConstants.Chat.Send,

                PermissionConstants.Dashboard.ViewOwn,
            },

            // RestaurantStaff: Nhân viên quán
            [Guid.Parse("33333333-3333-3333-3333-333333333333")] = new List<string>
            {
                // Quản lý thực đơn
                PermissionConstants.Products.View,
                PermissionConstants.Products.ToggleAvailability,
                PermissionConstants.Categories.View,

                // Quản lý đơn hàng
                PermissionConstants.Orders.View,
                PermissionConstants.Orders.ViewHistory,
                PermissionConstants.Orders.Confirm,
                PermissionConstants.Orders.UpdateStatus,
                PermissionConstants.Orders.OutOfStock,
                PermissionConstants.Orders.StartPreparing,
                PermissionConstants.Orders.MarkAsReady,
                PermissionConstants.Orders.RetryDispatch,
                PermissionConstants.Orders.Cancel,            // Nhân viên hủy khi hết hàng

                // Nhà hàng & Đánh giá
                PermissionConstants.Restaurants.View,
                PermissionConstants.Restaurants.Apply,
                PermissionConstants.Review.View,
                PermissionConstants.Dashboard.ViewOwn,

                // Quản lý tài khoản
                PermissionConstants.Accounts.View,
                PermissionConstants.Accounts.ViewOwn,
                PermissionConstants.Accounts.UpdateOwn,
                PermissionConstants.Accounts.ChangePassword,

                // Voucher, Ví, Thông báo & Chat đơn hàng
                PermissionConstants.Vouchers.Apply,
                PermissionConstants.Vouchers.ViewRestaurant,
                PermissionConstants.Wallet.View,
                PermissionConstants.Notifications.View,
                PermissionConstants.Notifications.MarkAsRead,
                PermissionConstants.Notifications.Delete,
                PermissionConstants.Chat.View,
                PermissionConstants.Chat.Send,
            },

            // Shipper: Tài xế giao hàng
            [Guid.Parse("44444444-4444-4444-4444-444444444444")] = new List<string>
            {
                // Quản lý đơn hàng
                PermissionConstants.Orders.View,
                PermissionConstants.Orders.ViewHistory,
                PermissionConstants.Orders.UpdateStatus,
                PermissionConstants.Orders.MarkAsDelivered,

                // Quản lý tài xế
                PermissionConstants.Shippers.ApplyAsShipper,
                PermissionConstants.Shippers.AcceptOrder,
                PermissionConstants.Shippers.ViewDashboard,
                PermissionConstants.Shippers.ViewAssignedOrders,
                PermissionConstants.Shippers.ViewOrderDetails,
                PermissionConstants.Shippers.ConfirmPickup,
                PermissionConstants.Shippers.MarkDeliverySuccess,
                PermissionConstants.Shippers.ViewDashboardStats,
                PermissionConstants.Shippers.ViewDeliveryHistory,
                PermissionConstants.Shippers.ProposeOrderChange,
                PermissionConstants.Shippers.ViewProposals,
                PermissionConstants.Shippers.CancelAssignedOrder,
                PermissionConstants.Shippers.ViewEarnings,
                PermissionConstants.Shippers.UpdateAvailability,
                PermissionConstants.Shippers.UpdateLocation,

                // Quản lý tài khoản
                PermissionConstants.Accounts.View,
                PermissionConstants.Accounts.ViewOwn,
                PermissionConstants.Accounts.UpdateOwn,
                PermissionConstants.Accounts.ChangePassword,

                // Xem địa chỉ giao hàng
                PermissionConstants.Address.View,
                PermissionConstants.Address.Create,
                PermissionConstants.Address.Edit,
                PermissionConstants.Address.Delete,
                PermissionConstants.Address.SetDefault,
                PermissionConstants.Dashboard.ViewOwn,

                // Đăng ký nhà hàng, Voucher, Ví, Thông báo & Chat đơn hàng
                PermissionConstants.Restaurants.Apply,
                PermissionConstants.Vouchers.Apply,
                PermissionConstants.Wallet.View,
                PermissionConstants.Notifications.View,
                PermissionConstants.Notifications.MarkAsRead,
                PermissionConstants.Notifications.Delete,
                PermissionConstants.Chat.View,
                PermissionConstants.Chat.Send,
            },

            // Customer: Khách hàng
            [Guid.Parse("55555555-5555-5555-5555-555555555555")] = new List<string>
            {
                // Xem sản phẩm & danh mục
                PermissionConstants.Products.View,
                PermissionConstants.Categories.View,

                // Quản lý giỏ hàng
                PermissionConstants.Cart.View,
                PermissionConstants.Cart.AddItem,
                PermissionConstants.Cart.UpdateItem,
                PermissionConstants.Cart.RemoveItem,
                PermissionConstants.Cart.ClearCart,

                // Quản lý đơn hàng
                PermissionConstants.Orders.Create,
                PermissionConstants.Orders.View,
                PermissionConstants.Orders.ViewHistory,
                PermissionConstants.Orders.RespondToProposal,
                PermissionConstants.Orders.Cancel,            // Khách tự hủy đơn chưa xác nhận

                // Quản lý địa chỉ
                PermissionConstants.Address.View,
                PermissionConstants.Address.Create,
                PermissionConstants.Address.Edit,
                PermissionConstants.Address.Delete,
                PermissionConstants.Address.SetDefault,

                // Quản lý đánh giá
                PermissionConstants.Review.Create,
                PermissionConstants.Review.Edit,
                PermissionConstants.Review.View,

                // Quản lý tài khoản
                PermissionConstants.Accounts.View,
                PermissionConstants.Accounts.ViewOwn,
                PermissionConstants.Accounts.UpdateOwn,
                PermissionConstants.Accounts.ChangePassword,

                // Đăng ký đối tác, Voucher, Ví, Thông báo & Chat đơn hàng
                PermissionConstants.Shippers.ApplyAsShipper,
                PermissionConstants.Restaurants.Apply,
                PermissionConstants.Vouchers.Apply,
                PermissionConstants.Wallet.View,
                PermissionConstants.Notifications.View,
                PermissionConstants.Notifications.MarkAsRead,
                PermissionConstants.Notifications.Delete,
                PermissionConstants.Chat.View,
                PermissionConstants.Chat.Send,
            }
        };
        var rolePermissionData = new List<RolePermission>();
        foreach (var role in rolePermissions)
        {
            foreach(var permissionName in role.Value.Distinct()) // đảm bảo không có quyền trùng lặp trong cùng 1 role
            {
                rolePermissionData.Add(new RolePermission
                {
                    RoleId = role.Key,
                    PermissionId = PermissionIdGenerator.Generate(permissionName)
                });
            }
        }
        modelBuilder.Entity<RolePermission>().HasData(rolePermissionData);
    }

}