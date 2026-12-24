using FoodDelivery.Common;
using FoodDelivery.Constants;
using FoodDelivery.DTOs.Cart;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.DTOs.Order;
using FoodDelivery.DTOs.Shipping;
using FoodDelivery.Entities;
using FoodDelivery.Repositories;
using FoodDelivery.Repositories.Implementations;
using FoodDelivery.Repositories.Implements;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Implementations;
using FoodDelivery.Service.Implements;
using FoodDelivery.Service.Implements.Modifiers;
using FoodDelivery.Service.Implements.Payment;
using FoodDelivery.Service.Implements.StateMachine;
using FoodDelivery.Service.Interfaces;
using FoodDelivery.Service.Interfaces.IModifiers;
using FoodDelivery.Service.Interfaces.IPayment;
using FoodDelivery.Service.Interfaces.IShipping;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace FoodDelivery.Tests;

public class ProductModifierTests
{
    [Fact]
    public void DecoratorPricing_StacksBaseProductAndMultipleModifiersWithCostAndCanonicalSignature()
    {
        var sizeGroup = new ModifierGroup { Id = Guid.NewGuid(), Name = "Chọn Size" };
        var toppingGroup = new ModifierGroup { Id = Guid.NewGuid(), Name = "Topping" };

        var sizeL = new ModifierOption
        {
            Id = Guid.NewGuid(),
            ModifierGroupId = sizeGroup.Id,
            ModifierGroup = sizeGroup,
            Name = "Size L",
            PriceDelta = 10_000m,
            CostDelta = 4_000m
        };
        var pearl = new ModifierOption
        {
            Id = Guid.NewGuid(),
            ModifierGroupId = toppingGroup.Id,
            ModifierGroup = toppingGroup,
            Name = "Trân châu trắng",
            PriceDelta = 8_000m,
            CostDelta = 2_500m
        };
        var product = new Product
        {
            Id = Guid.NewGuid(),
            Name = "Trà sữa truyền thống",
            Price = 30_000m,
            CostPrice = 12_000m
        };

        var calculator = new ProductPriceCalculator();
        var result = calculator.Calculate(product, new[] { sizeL, pearl });

        Assert.Equal(30_000m, result.BasePrice);
        Assert.Equal(48_000m, result.EffectiveUnitPrice);
        Assert.Equal(18_500m, result.EffectiveUnitCost);
        Assert.Equal("Trà sữa truyền thống (Size L, Trân châu trắng)", result.Summary);
        Assert.Equal(2, result.Snapshots.Count);
        Assert.Equal("Chọn Size", result.Snapshots[0].GroupName);
        Assert.Equal("Trân châu trắng", result.Snapshots[1].OptionName);

        // Signature must be identical regardless of input ordering
        var sigForward = calculator.BuildSignature(new[] { sizeL.Id, pearl.Id });
        var sigReversed = calculator.BuildSignature(new[] { pearl.Id, sizeL.Id });
        Assert.Equal(sigForward, sigReversed);
        Assert.Equal(sigForward, result.ModifierSignature);
    }

    [Fact]
    public async Task ValidationChain_EnforcesDuplicatesBelongingAvailabilityRequiredAndBounds()
    {
        var chain = new ModifierValidationChain(new IModifierValidationHandler[]
        {
            new GroupSelectionBoundsHandler(),
            new OptionAvailabilityHandler(),
            new OptionBelongsToProductHandler(),
            new DuplicateOptionCheckHandler()
        });

        var product = new Product { Id = Guid.NewGuid(), Name = "Trà sữa" };

        var sizeGroup = new ModifierGroup
        {
            Id = Guid.NewGuid(),
            Name = "Size",
            SelectionType = ModifierSelectionType.Single,
            IsRequired = true,
            MinSelect = 1,
            MaxSelect = 1
        };
        var sizeM = new ModifierOption { Id = Guid.NewGuid(), ModifierGroupId = sizeGroup.Id, ModifierGroup = sizeGroup, Name = "Size M", IsAvailable = true };
        var sizeL = new ModifierOption { Id = Guid.NewGuid(), ModifierGroupId = sizeGroup.Id, ModifierGroup = sizeGroup, Name = "Size L", IsAvailable = true };
        sizeGroup.Options.Add(sizeM);
        sizeGroup.Options.Add(sizeL);

        var toppingGroup = new ModifierGroup
        {
            Id = Guid.NewGuid(),
            Name = "Topping",
            SelectionType = ModifierSelectionType.Multiple,
            IsRequired = false,
            MinSelect = 0,
            MaxSelect = 1
        };
        var t1 = new ModifierOption { Id = Guid.NewGuid(), ModifierGroupId = toppingGroup.Id, ModifierGroup = toppingGroup, Name = "Trân châu", IsAvailable = true };
        var t2 = new ModifierOption { Id = Guid.NewGuid(), ModifierGroupId = toppingGroup.Id, ModifierGroup = toppingGroup, Name = "Thạch dừa", IsAvailable = true };
        var tOut = new ModifierOption { Id = Guid.NewGuid(), ModifierGroupId = toppingGroup.Id, ModifierGroup = toppingGroup, Name = "Pudding hết", IsAvailable = false };
        toppingGroup.Options.Add(t1);
        toppingGroup.Options.Add(t2);
        toppingGroup.Options.Add(tOut);

        var groups = new List<ModifierGroup> { sizeGroup, toppingGroup };

        // 1. Duplicate option ID rejected by Link 1
        var dup = await chain.ValidateAsync(product, groups, new[] { sizeM.Id, sizeM.Id });
        Assert.False(dup.IsSuccess);
        Assert.Equal("DUPLICATE_MODIFIER_OPTION", dup.ErrorCode);

        // 2. Foreign option ID rejected by Link 2
        var foreign = await chain.ValidateAsync(product, groups, new[] { sizeM.Id, Guid.NewGuid() });
        Assert.False(foreign.IsSuccess);
        Assert.Equal("MODIFIER_OPTION_INVALID", foreign.ErrorCode);

        // 3. Unavailable option rejected by Link 3
        var unavail = await chain.ValidateAsync(product, groups, new[] { sizeM.Id, tOut.Id });
        Assert.False(unavail.IsSuccess);
        Assert.Equal("MODIFIER_OPTION_UNAVAILABLE", unavail.ErrorCode);

        // 4. Missing required group rejected by Link 4
        var missingReq = await chain.ValidateAsync(product, groups, new[] { t1.Id });
        Assert.False(missingReq.IsSuccess);
        Assert.Equal("MODIFIER_SELECTION_REQUIRED", missingReq.ErrorCode);

        // 5. Exceeding Single/Multiple max bounds rejected by Link 4
        var twoSizes = await chain.ValidateAsync(product, groups, new[] { sizeM.Id, sizeL.Id });
        Assert.False(twoSizes.IsSuccess);
        Assert.Equal("MODIFIER_SELECTION_LIMIT", twoSizes.ErrorCode);

        var twoToppings = await chain.ValidateAsync(product, groups, new[] { sizeM.Id, t1.Id, t2.Id });
        Assert.False(twoToppings.IsSuccess);
        Assert.Equal("MODIFIER_SELECTION_LIMIT", twoToppings.ErrorCode);

        // 6. Valid selection passes entire chain
        var ok = await chain.ValidateAsync(product, groups, new[] { t1.Id, sizeL.Id });
        Assert.True(ok.IsSuccess);
        Assert.Equal(2, ok.Data!.Count);
        Assert.Equal(sizeL.Id, ok.Data[0].Id); // ordered canonically by group order
    }

    [Fact]
    public async Task CartAndOrder_SeparateVariantsBySignatureAndFreezeImmutableSnapshots()
    {
        await using var db = await ModifierTestDatabase.CreateAsync();
        var resolver = db.CreateResolver();
        var cartService = new CartService(
            new CartRepository(db.Context),
            new CartItemRepository(db.Context),
            new ProductRepository(db.Context),
            new UnitOfWork(db.Context),
            resolver);

        // Add same product with two different modifier combinations -> 2 separate cart lines
        var addM = await cartService.AddCartItemAsync(db.CustomerId, new CartItemRequest
        {
            ProductId = db.ProductId,
            Quantity = 1,
            ModifierOptionIds = new List<Guid> { db.SizeMId }
        });
        var addL = await cartService.AddCartItemAsync(db.CustomerId, new CartItemRequest
        {
            ProductId = db.ProductId,
            Quantity = 1,
            ModifierOptionIds = new List<Guid> { db.SizeLId, db.PearlId }
        });
        // Add Size M again -> increments existing Size M cart line quantity to 2
        var addMAgain = await cartService.AddCartItemAsync(db.CustomerId, new CartItemRequest
        {
            ProductId = db.ProductId,
            Quantity = 1,
            ModifierOptionIds = new List<Guid> { db.SizeMId }
        });

        Assert.True(addM.IsSuccess);
        Assert.True(addL.IsSuccess);
        Assert.True(addMAgain.IsSuccess);

        var cartRes = await cartService.GetCartAsync(db.CustomerId, 1, 10);
        Assert.True(cartRes.IsSuccess);
        var cartItems = cartRes.Data!.Data.ToList();
        Assert.Equal(2, cartItems.Count);

        var lineM = cartItems.Single(i => i.Quantity == 2);
        var lineL = cartItems.Single(i => i.Quantity == 1);
        Assert.Equal(30_000m, lineM.Price); // 30k + 0
        Assert.Equal(48_000m, lineL.Price); // 30k + 10k + 8k
        Assert.Equal(2, lineL.Modifiers.Count);

        // Checkout both cart lines into an Order
        var orderService = db.CreateOrderService(resolver);
        var checkout = await orderService.CheckoutAsync(db.CustomerId, new CheckoutRequestDto
        {
            AddressId = db.AddressId,
            CartItemIds = new List<Guid> { lineM.Id, lineL.Id },
            ShippingService = "Standard",
            PaymentMethod = PaymentMethod.Cash
        });

        Assert.True(checkout.IsSuccess);
        Assert.Equal(108_000m, checkout.Data!.Subtotal); // 2*30k + 1*48k

        // Mutate the topping price & name in the live catalog AFTER order placement
        var livePearl = await db.Context.ModifierOptions.SingleAsync(o => o.Id == db.PearlId);
        livePearl.Name = "Trân châu đổi tên";
        livePearl.PriceDelta = 20_000m;
        await db.Context.SaveChangesAsync();

        // OrderDetail must preserve the immutable snapshot from checkout time!
        var detail = await orderService.GetOrderDetailAsync(
            db.CustomerId,
            new List<string> { "Customer" },
            checkout.Data.OrderId);

        Assert.True(detail.IsSuccess);
        var orderedLineL = detail.Data!.Items.Single(i => i.Quantity == 1);
        Assert.Equal(48_000m, orderedLineL.UnitPrice);
        var frozenPearl = orderedLineL.Modifiers.Single(m => m.ModifierOptionId == db.PearlId);
        Assert.Equal("Trân châu trắng", frozenPearl.OptionName);
        Assert.Equal(8_000m, frozenPearl.PriceDelta);
    }

    private sealed class ModifierTestDatabase : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;

        private ModifierTestDatabase(
            SqliteConnection connection,
            FoodContext context,
            Guid customerId,
            Guid addressId,
            Guid productId,
            Guid sizeMId,
            Guid sizeLId,
            Guid pearlId)
        {
            _connection = connection;
            Context = context;
            CustomerId = customerId;
            AddressId = addressId;
            ProductId = productId;
            SizeMId = sizeMId;
            SizeLId = sizeLId;
            PearlId = pearlId;
        }

        public FoodContext Context { get; }
        public Guid CustomerId { get; }
        public Guid AddressId { get; }
        public Guid ProductId { get; }
        public Guid SizeMId { get; }
        public Guid SizeLId { get; }
        public Guid PearlId { get; }

        public IProductModifierResolver CreateResolver()
        {
            var chain = new ModifierValidationChain(new IModifierValidationHandler[]
            {
                new DuplicateOptionCheckHandler(),
                new OptionBelongsToProductHandler(),
                new OptionAvailabilityHandler(),
                new GroupSelectionBoundsHandler()
            });
            return new ProductModifierResolver(
                new ModifierRepository(Context),
                chain,
                new ProductPriceCalculator());
        }

        public OrderService CreateOrderService(IProductModifierResolver resolver)
        {
            var notificationService = new Mock<INotificationService>();
            notificationService
                .Setup(s => s.CreateNotificationAsync(It.IsAny<Guid>(), It.IsAny<NotificationRequest>()))
                .ReturnsAsync(Result<NotificationResponse>.Success(new NotificationResponse()));

            var userRepository = new Mock<IUserRepository>();
            userRepository
                .Setup(r => r.GetUsersByRoleAsync("admin"))
                .ReturnsAsync(new List<User>());

            var shippingEstimation = new Mock<IShippingEstimationService>();
            shippingEstimation
                .Setup(s => s.EstimateAsync(
                    It.IsAny<Guid>(),
                    It.IsAny<Guid>(),
                    It.IsAny<string>(),
                    It.IsAny<decimal>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<ShippingFeeResult>.Success(
                    new ShippingFeeResult(15_000m, new RouteInfo(1.5, 10, "Test"))));

            var walletService = new WalletService(new WalletRepository(Context), new UnitOfWork(Context));
            var gatewayResolver = new PaymentGatewayResolver(new IPaymentGateway[]
            {
                new CashPaymentGateway(),
                new WalletPaymentGateway(walletService)
            });

            return new OrderService(
                new ProductRepository(Context),
                new OrderRepository(Context),
                new CartItemRepository(Context),
                new AddressRepository(Context),
                new RestaurantRepository(Context),
                notificationService.Object,
                userRepository.Object,
                Mock.Of<IShipperRepository>(),
                new OrderStateMachine(),
                new RoleRepository(Context),
                Mock.Of<IStaffRepository>(),
                shippingEstimation.Object,
                gatewayResolver,
                walletService,
                new HttpContextAccessor { HttpContext = new DefaultHttpContext() },
                new UnitOfWork(Context),
                modifierResolver: resolver);
        }

        public static async Task<ModifierTestDatabase> CreateAsync()
        {
            var connection = new SqliteConnection("Data Source=:memory:");
            await connection.OpenAsync();
            var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
                .UseSqlite(connection)
                .Options);
            await context.Database.EnsureCreatedAsync();

            var now = DateTime.UtcNow;
            var customer = new User
            {
                FullName = "Modifier Customer",
                Email = $"mod-{Guid.NewGuid():N}@example.test",
                Phone = "0909000001"
            };
            var owner = new User
            {
                FullName = "MilkTea Owner",
                Email = $"owner-{Guid.NewGuid():N}@example.test",
                Phone = "0909000002"
            };
            var address = new Address
            {
                User = customer,
                Label = "Nhà",
                FullAddress = "100 Lê Lợi",
                ReceiverName = customer.FullName,
                PhoneNumber = customer.Phone,
                Latitude = 10.7769,
                Longitude = 106.7009,
                IsDefault = true
            };
            var restaurant = new Restaurant
            {
                Owner = owner,
                Name = "Trà Sữa EatRush",
                Address = "50 Nguyễn Huệ",
                Phone = "0909000003",
                ApplicationStatus = RestaurantApplicationStatus.Approved,
                IsOpen = true,
                Latitude = 10.7780,
                Longitude = 106.7015
            };
            var category = new Category { Name = "Trà sữa", Restaurant = restaurant, CreatedAt = now };
            var product = new Product
            {
                Id = Guid.NewGuid(),
                Name = "Trà sữa truyền thống",
                Price = 30_000m,
                CostPrice = 12_000m,
                IsAvailable = true,
                Category = category,
                Restaurant = restaurant
            };

            var sizeGroup = new ModifierGroup
            {
                Restaurant = restaurant,
                Name = "Chọn Size",
                SelectionType = ModifierSelectionType.Single,
                IsRequired = true,
                MinSelect = 1,
                MaxSelect = 1,
                DisplayOrder = 0
            };
            var sizeM = new ModifierOption { ModifierGroup = sizeGroup, Name = "Size M", PriceDelta = 0m, CostDelta = 0m, DisplayOrder = 0 };
            var sizeL = new ModifierOption { ModifierGroup = sizeGroup, Name = "Size L", PriceDelta = 10_000m, CostDelta = 4_000m, DisplayOrder = 1 };
            sizeGroup.Options.Add(sizeM);
            sizeGroup.Options.Add(sizeL);

            var toppingGroup = new ModifierGroup
            {
                Restaurant = restaurant,
                Name = "Topping",
                SelectionType = ModifierSelectionType.Multiple,
                IsRequired = false,
                MinSelect = 0,
                MaxSelect = 3,
                DisplayOrder = 1
            };
            var pearl = new ModifierOption { ModifierGroup = toppingGroup, Name = "Trân châu trắng", PriceDelta = 8_000m, CostDelta = 2_500m, DisplayOrder = 0 };
            toppingGroup.Options.Add(pearl);

            context.Users.AddRange(customer, owner);
            context.Addresses.Add(address);
            context.Restaurants.Add(restaurant);
            context.Categories.Add(category);
            context.Products.Add(product);
            context.ModifierGroups.AddRange(sizeGroup, toppingGroup);
            context.ProductModifierGroups.AddRange(
                new ProductModifierGroup { Product = product, ModifierGroup = sizeGroup, DisplayOrder = 0 },
                new ProductModifierGroup { Product = product, ModifierGroup = toppingGroup, DisplayOrder = 1 });
            await context.SaveChangesAsync();

            return new ModifierTestDatabase(
                connection,
                context,
                customer.Id,
                address.Id,
                product.Id,
                sizeM.Id,
                sizeL.Id,
                pearl.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
