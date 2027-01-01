using FoodDelivery.Common;
using FoodDelivery.Common.Options;
using FoodDelivery.DTOs.Order;
using FoodDelivery.DTOs.Notification;
using FoodDelivery.Entities;
using FoodDelivery.Repositories.Interfaces;
using FoodDelivery.Service.Interfaces;
using Microsoft.EntityFrameworkCore;
using FoodDelivery.Service.Implements.StateMachine;
using FoodDelivery.Service.StateMachine;
using FoodDelivery.Repositories;
using FoodDelivery.Constants;
using FoodDelivery.DTOs.Modifier;
using FoodDelivery.Service.Interfaces.IFinance;
using FoodDelivery.Service.Interfaces.IModifiers;
using FoodDelivery.Service.Interfaces.IShipping;
using FoodDelivery.Service.Interfaces.IPayment;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FoodDelivery.Service.Implementations;
public class OrderService :IOrderService
{
    private readonly IProductRepository _productRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly ICartItemRepository _cartItemRepository;
    private readonly IAddressRepository _addressRepository;
    private readonly IRestaurantRepository _restaurantRepository;
    private readonly INotificationService _notificationService;
    private readonly IUserRepository _userRepository;
    private readonly IShipperRepository _shipperRepository;
    private readonly IOrderStateMachine _orderStateMachine;
    private readonly IRoleRepository _roleRepository;
    private readonly IStaffRepository _staffRepository;
    private readonly IShippingEstimationService _shippingEstimation;
    private readonly IPaymentGatewayResolver _paymentGatewayResolver;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IWalletService _walletService;
    private readonly IVoucherService? _voucherService;
    private readonly IOrderAutomationService? _orderAutomationService;
    private readonly IOrderChatService? _orderChatService;
    private readonly IProductModifierResolver? _modifierResolver;
    private readonly IOrderSettlementService? _orderSettlementService;
    private readonly IPlatformWalletRepository? _platformWalletRepository;
    private readonly int _vnPayPaymentTimeoutMinutes;
    private readonly ILogger<OrderService> _logger;
    private readonly IUnitOfWork _unitOfWork;
    public OrderService (
        IProductRepository productRepo,
        IOrderRepository orderRepo,  
        ICartItemRepository cartItemRepo,
        IAddressRepository addressRepo,
        IRestaurantRepository restaurantRepository,
        INotificationService notificationService,
        IUserRepository userRepository,
        IShipperRepository shipperRepository,
        IOrderStateMachine orderStateMachine,
        IRoleRepository roleRepository,
        IStaffRepository staffRepository,
        IShippingEstimationService shippingEstimation,
        IPaymentGatewayResolver paymentGatewayResolver,
        IWalletService walletService,
        IHttpContextAccessor httpContextAccessor,
        IUnitOfWork unitOfWork,
        IVoucherService? voucherService = null,
        IOrderAutomationService? orderAutomationService = null,
        IOrderChatService? orderChatService = null,
        IProductModifierResolver? modifierResolver = null,
        IOrderSettlementService? orderSettlementService = null,
        IPlatformWalletRepository? platformWalletRepository = null,
        IOptions<OrderAutomationOptions>? automationOptions = null,
        ILogger<OrderService>? logger = null)
    {
        _productRepository = productRepo;
        _orderRepository = orderRepo;
        _orderStateMachine = orderStateMachine;
        _unitOfWork = unitOfWork;
        _cartItemRepository = cartItemRepo;
        _addressRepository = addressRepo;
        _restaurantRepository = restaurantRepository;
        _notificationService = notificationService;
        _userRepository = userRepository;
        _shipperRepository = shipperRepository;
        _roleRepository = roleRepository;
        _staffRepository = staffRepository;
        _shippingEstimation = shippingEstimation;
        _paymentGatewayResolver = paymentGatewayResolver;
        _walletService = walletService;
        _httpContextAccessor = httpContextAccessor;
        _voucherService = voucherService;
        _orderAutomationService = orderAutomationService;
        _orderChatService = orderChatService;
        _modifierResolver = modifierResolver;
        _orderSettlementService = orderSettlementService;
        _platformWalletRepository = platformWalletRepository;
        _vnPayPaymentTimeoutMinutes = Math.Max(1, automationOptions?.Value?.VnPayPaymentTimeoutMinutes ?? 15);
        _logger = logger ?? NullLogger<OrderService>.Instance;
    }

    private static bool IsAwaitingOnlinePayment(Order order) =>
        order.OrderDetail.PaymentMethod == PaymentMethod.VnPay
        && order.OrderDetail.PaymentStatus == PaymentStatus.Unpaid;

    private DateTime? ComputePaymentExpiresAt(
        DateTime createdAtUtc,
        OrderStatus status,
        PaymentMethod paymentMethod,
        PaymentStatus paymentStatus)
    {
        if (status != OrderStatus.Pending
            || paymentMethod != PaymentMethod.VnPay
            || paymentStatus != PaymentStatus.Unpaid)
        {
            return null;
        }
        return DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc).AddMinutes(_vnPayPaymentTimeoutMinutes);
    }

    private async Task<decimal> GetCurrentPlatformFeeAsync()
    {
        if (_platformWalletRepository is null)
            return 0m;

        var treasury = await _platformWalletRepository.GetOrCreateTreasuryAsync();
        return Math.Max(0m, treasury.PlatformFeePerOrder);
    }

    private async Task NotifyRestaurantUsersAsync(Guid restaurantId, NotificationRequest request)
    {
        var recipientIds = await _restaurantRepository.GetNotificationRecipientIdsAsync(restaurantId);
        foreach (var recipientId in recipientIds)
            await CreateRequiredNotificationAsync(recipientId, request);
    }

    private async Task CreateRequiredNotificationAsync(Guid userId, NotificationRequest request)
    {
        var result = await _notificationService.CreateNotificationAsync(userId, request);
        if (!result.IsSuccess)
            throw new InvalidOperationException($"Failed to create notification for user {userId}: {result.Message}");
    }

    private async Task TryTriggerImmediateOfferAsync(Guid orderId)
    {
        if (_orderAutomationService is null)
            return;

        try
        {
            await _orderAutomationService.TryOfferOrderImmediatelyAsync(orderId);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send immediate dispatch offer for OrderId={OrderId}", orderId);
        }
    }

    private async Task NotifyAssignedShipperAsync(Order order, string title, string message)
    {
        if (order.OrderDetail.ShipperId is not Guid shipperId)
            return;

        var shipperUserId = await _shipperRepository.GetUserIdByShipperIdAsync(shipperId);
        if (shipperUserId is not Guid userId)
            throw new InvalidOperationException($"Assigned shipper {shipperId} has no user account.");

        await CreateRequiredNotificationAsync(userId, new NotificationRequest
        {
            Title = title,
            Message = message,
            Type = (int)NotificationType.DELIVERY,
            Link = "/shipper/assigned"
        });
    }
    
    /// Resolve ActorRole từ userId bằng cách query UserRoles.
    private async Task<ActorRole?> ResolveActorRoleAsync(Guid userId)
    {
        var roles = await _roleRepository.GetRolesByUserIdAsync(userId);
        var roleIds = roles.Select(r => r.Id).ToList();
        if (roleIds.Contains(RoleIds.Admin))           return ActorRole.Admin;
        if (roleIds.Contains(RoleIds.RestaurantOwner)) return ActorRole.RestaurantOwner;
        if (roleIds.Contains(RoleIds.RestaurantStaff)) return ActorRole.RestaurantStaff;
        if (roleIds.Contains(RoleIds.Shipper))         return ActorRole.Shipper;
        if (roleIds.Contains(RoleIds.Customer))        return ActorRole.Customer;
        return null;
    }

    /// Kiểm tra user có thuộc nhà hàng này không.
    /// - Owner: check Restaurant.OwnerId
    /// - Staff: check Staff table
    private async Task<bool> IsUserInRestaurantAsync(Guid userId, Guid restaurantId, ActorRole actorRole)
    {
        if (actorRole == ActorRole.RestaurantOwner)
        {
            var restaurant = await _restaurantRepository.GetByIdAsync(restaurantId);
            return restaurant != null && restaurant.OwnerId == userId;
        }
        else if (actorRole == ActorRole.RestaurantStaff)
        {
            var isStaff = await _staffRepository.IsStaffOfRestaurantAsync(userId, restaurantId);
            return isStaff;
        }
        return false;
    }
    /// Áp dụng transition — thay thế mọi if (status != X) rải rác.
    /// Tự động: check state machine → cập nhật status → ghi history → chạy side effect.
    private async Task<Result> ApplyTransitionAsync(
        Order order,
        OrderAction action,
        ActorRole actor,
        Guid actorUserId,
        string historyNote,
        Func<Order, Task>? onSuccess = null,
        Action<Order>? beforeSave = null,
        bool transactionalSideEffects = false)
    {
        var current = order.OrderDetail.Status;

        if (!_orderStateMachine.CanTransition(current, action, actor, order))
        {
            return HttpErrors.BadRequest(
                "INVALID_STATUS",
                $"Không thể thực hiện '{action}' ở trạng thái '{current}'.");
        }

        var next = _orderStateMachine.GetNextStatus(current, action, actor, order);
        order.OrderDetail.Status = next;
        if (next == OrderStatus.Confirmed
            && action is OrderAction.Confirm or OrderAction.AcceptProposal)
        {
            order.OrderDetail.DispatchStatus = DispatchStatus.Searching;
            order.OrderDetail.DispatchStartedAt = DateTime.UtcNow;
        }
        if (next == OrderStatus.Cancelled
            && action is OrderAction.CancelByCustomer or OrderAction.CancelByAdmin or OrderAction.CancelByRestaurant
            && order.OrderDetail.ShipperId is not null)
        {
            order.OrderDetail.ShipperCancellationCompensationPending = true;
        }
        beforeSave?.Invoke(order);

        await _orderRepository.AddOrderHistoryAsync(new OrderStatusHistory
        {
            OrderId = order.Id,
            Status = next,
            ChangeByUserId = actorUserId,
            ChangedAt = DateTime.UtcNow,
            Note = historyNote,
            ActionBy = MapActor(actor)
        });

        await using var transaction = transactionalSideEffects || next == OrderStatus.Cancelled
            ? await _unitOfWork.BeginTransactionAsync()
            : null;

        try
        {
            if (next == OrderStatus.Cancelled && _voucherService is not null)
            {
                await _voucherService.ReleaseForOrderAsync(order.Id);
            }

            if (next == OrderStatus.Cancelled && order.OrderDetail.PaymentStatus == PaymentStatus.Paid)
            {
                order.OrderDetail.PaymentStatus = PaymentStatus.Refunded;
                await _walletService.CreditAsync(
                    order.CustomerId,
                    order.TotalAmount,
                    WalletTransactionType.OrderRefund,
                    order.Id,
                    $"Hoàn tiền đơn hàng {order.OrderCode} đã bị hủy.");
            }

            await _unitOfWork.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction is not null)
                await transaction.RollbackAsync();
            return HttpErrors.Conflict("ORDER_CHANGED", "Đơn hàng vừa được cập nhật. Vui lòng tải lại và thử lại.");
        }

        if (onSuccess != null)
            await onSuccess(order);

        if (next == OrderStatus.Completed && _orderSettlementService is not null)
            await _orderSettlementService.SettleOrderAsync(order.Id, actorUserId);

        if (transaction is not null)
            await transaction.CommitAsync();

        if (_orderChatService is not null)
        {
            if (next == OrderStatus.WaitingCustomerDecision)
            {
                await _orderChatService.PostSystemMessageAsync(
                    order.Id,
                    OrderChatChannel.CustomerRestaurant,
                    actorUserId,
                    $"Nhà hàng đã báo hết món ({historyNote}). Hai bên có thể trao đổi trực tiếp tại đây trước khi khách xác nhận hoặc hủy đơn.");
                await _orderChatService.NotifyOrderStateChangedAsync(order.Id, next);
            }
            else if (next is OrderStatus.Completed or OrderStatus.Cancelled)
            {
                await _orderChatService.NotifyOrderStateChangedAsync(order.Id, next);
            }
        }

        return Result.Success();
    }
    /// Shortcut: tìm order theo id rồi apply transition.
    private async Task<Result> TransitionByIdAsync(
        Guid orderId,
        OrderAction action,
        ActorRole actor,
        Guid actorUserId,
        string historyNote,
        Func<Order, Task>? onSuccess = null)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        return await ApplyTransitionAsync(
            order, action, actor, actorUserId, historyNote, onSuccess);
    }
    private static OrderActionBy MapActor(ActorRole actor) => actor switch
    {
        ActorRole.Customer        => OrderActionBy.Customer,
        ActorRole.Admin           => OrderActionBy.Admin,
        ActorRole.Shipper         => OrderActionBy.Shipper,
        ActorRole.RestaurantOwner => OrderActionBy.RestaurantOwner,
        ActorRole.RestaurantStaff => OrderActionBy.RestaurantStaff,
        _                         => OrderActionBy.System
    };
    public async Task<Result<CreateOrderResponseDto>> BuyNowAsync(Guid customerId,BuyNowRequestDto request)
    {
        if(request.Quantity <= 0)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("INVALID_QUANTITY", "Số lượng phải lớn hơn 0");
        }
        var product = await _productRepository.GetByIdAsync(request.ProductId);
        if(product == null)
        {
            return HttpErrors.NotFound<CreateOrderResponseDto>("PRODUCT_NOT_FOUND", "Không tìm thấy sản phẩm.");
        }
        if (!product.IsAvailable)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("PRODUCT_UNAVAILABLE", "Đơn hang đang có sản phẩm ngừng bán");
        }
        var statusRestaurant = await _restaurantRepository.GetByIdAsync(product.RestaurantId);
        if(statusRestaurant != null &&statusRestaurant.IsOpen == false)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("RESTAURANT_CLOSE", statusRestaurant.ClosingMessage ?? "Quán tạm nghỉ. Bạn có thể quay lại vào hôm sau.");
        }
        var resolvedUnitPrice = product.Price;
        var resolvedUnitCost = product.CostPrice;
        var resolvedSnapshots = new List<SelectedModifierSnapshotDto>();
        if (_modifierResolver is not null)
        {
            var modResult = await _modifierResolver.ResolveAndPriceAsync(product, request.ModifierOptionIds);
            if (!modResult.IsSuccess || modResult.Data is null)
            {
                return Result<CreateOrderResponseDto>.Failure(
                    modResult.ErrorCode ?? "MODIFIER_INVALID",
                    modResult.Message ?? "Tùy chọn món không hợp lệ.",
                    modResult.StatusCode);
            }

            resolvedUnitPrice = modResult.Data.EffectiveUnitPrice;
            resolvedUnitCost = modResult.Data.EffectiveUnitCost;
            resolvedSnapshots = modResult.Data.Snapshots.ToList();
        }

        var mainImage = product.ProductImages
            .OrderByDescending(img => img.IsMain)
            .ThenBy(img => img.DisplayOrder)
            .Select(img => img.ImageUrl)
            .FirstOrDefault() ?? string.Empty;

        var item = new List<CreateOrderItemDto>
        {
            new CreateOrderItemDto()
            {
                ProductId = product.Id,
                ProductImage = mainImage,
                ProductName = product.Name,
                Quantity  = request.Quantity,
                UnitPrice = resolvedUnitPrice,
                UnitCostSnapshot = resolvedUnitCost,
                Modifiers = resolvedSnapshots
            }
        };
        return await CreateOrderInternalAsync(
            customerId,
            request.AddressId,
            product.RestaurantId,
            item,
            request.Note,
            request.ShippingService,
            request.PaymentMethod,
            request.VoucherCode);

    }
    public async Task<Result<CreateOrderResponseDto>> CheckoutAsync(Guid customerId,CheckoutRequestDto request)
    {
        var cartItems = await _cartItemRepository.GetByIdsAsync(customerId,request.CartItemIds);
        if (cartItems == null || !cartItems.Any())
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("CART_EMPTY", "Đơn hàng phải có ít nhất một sản phẩm");
        }
        if (cartItems.Any(ci => ci.Quantity <= 0))
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("INVALID_QUANTITY", "Số lượng sản phẩm không hợp lệ");
        }
        if (cartItems.Any(ci=>ci.Cart.CustomerId != customerId))
        {
            return HttpErrors.Forbidden<CreateOrderResponseDto>("FORBIDDEN", "Không có quyền thanh toán giỏ hàng này");
        }
        if(cartItems.Any(ci=>ci.Product.IsAvailable == false))
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("PRODUCT_UNAVAILABLE", "Đơn hang đang có sản phẩm ngừng bán");
        }

        var restaurantIds = cartItems.Select(ci => ci.Product.RestaurantId).Distinct().ToList();
        if (restaurantIds.Count > 1)
            return HttpErrors.BadRequest<CreateOrderResponseDto>("MIXED_RESTAURANTS", "Không thể đặt hàng từ nhiều quán cùng lúc");

        var restaurantId = restaurantIds.First();

         var restaurant = await _restaurantRepository.GetByIdAsync(restaurantId);
        if (restaurant == null)
            return HttpErrors.BadRequest<CreateOrderResponseDto>("RESTAURANT_NOT_CONFIGURED", "Cửa hàng chưa được cấu hình.");
        if (!restaurant.IsOpen)
            return HttpErrors.BadRequest<CreateOrderResponseDto>("RESTAURANT_CLOSE", restaurant.ClosingMessage ?? "Quán tạm nghỉ.");
        var items = new List<CreateOrderItemDto>();
        foreach (var ci in cartItems)
        {
            var unitPrice = ci.Product.Price;
            var unitCost = ci.Product.CostPrice;
            var snapshots = new List<SelectedModifierSnapshotDto>();
            var optionIds = ci.Modifiers.Select(m => m.ModifierOptionId).ToList();

            if (_modifierResolver is not null)
            {
                var modResult = await _modifierResolver.ResolveAndPriceAsync(ci.Product, optionIds);
                if (!modResult.IsSuccess || modResult.Data is null)
                {
                    return Result<CreateOrderResponseDto>.Failure(
                        modResult.ErrorCode ?? "MODIFIER_INVALID",
                        modResult.Message ?? "Tùy chọn món trong giỏ hàng không còn hợp lệ.",
                        modResult.StatusCode);
                }

                unitPrice = modResult.Data.EffectiveUnitPrice;
                unitCost = modResult.Data.EffectiveUnitCost;
                snapshots = modResult.Data.Snapshots.ToList();
            }

            var mainImage = ci.Product.ProductImages
                .OrderByDescending(img => img.IsMain)
                .ThenBy(img => img.DisplayOrder)
                .Select(img => img.ImageUrl)
                .FirstOrDefault() ?? string.Empty;

            items.Add(new CreateOrderItemDto
            {
                ProductId = ci.Product.Id,
                ProductName = ci.Product.Name,
                ProductImage = mainImage,
                Quantity = ci.Quantity,
                UnitPrice = unitPrice,
                UnitCostSnapshot = unitCost,
                Modifiers = snapshots
            });
        }
        var result = await CreateOrderInternalAsync(
            customerId,
            request.AddressId,
            restaurantId,
            items,
            request.Note,
            request.ShippingService,
            request.PaymentMethod,
            request.VoucherCode);
        if (result.IsSuccess)
        {
            await _cartItemRepository.DeleteRangeAsync(cartItems);
            await _unitOfWork.SaveChangesAsync();
        }
        return result;
    }

    public async Task<Result<CreateOrderResponseDto>> CreateDirectOrderAsync(Guid customerId, DirectOrderRequestDto request)
    {
        if (request.Items == null || request.Items.Count == 0)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "ORDER_ITEMS_REQUIRED",
                "Đơn hàng phải có ít nhất một sản phẩm.");
        }

        if (request.Items.Any(i => i.ProductId == Guid.Empty || i.Quantity <= 0))
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "INVALID_QUANTITY",
                "Sản phẩm hoặc số lượng không hợp lệ.");
        }

        if (request.AddressId == Guid.Empty)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "ADDRESS_REQUIRED",
                "Vui lòng chọn địa chỉ giao hàng.");
        }

        var address = await _addressRepository.GetByIdAsync(request.AddressId);
        if (address == null)
        {
            return HttpErrors.NotFound<CreateOrderResponseDto>(
                "ADDRESS_NOT_FOUND",
                "Không tìm thấy địa chỉ giao hàng.");
        }

        if (address.UserId != customerId)
        {
            return HttpErrors.Forbidden<CreateOrderResponseDto>(
                "FORBIDDEN",
                "Không có quyền sử dụng địa chỉ này.");
        }

        var requestedProductIds = request.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await _productRepository.GetByIdsAsync(requestedProductIds);
        var productMap = products.ToDictionary(p => p.Id);

        if (productMap.Count != requestedProductIds.Count)
        {
            return HttpErrors.NotFound<CreateOrderResponseDto>(
                "PRODUCT_NOT_FOUND",
                "Một hoặc nhiều sản phẩm trong đơn không tồn tại.");
        }

        var unavailableProduct = requestedProductIds
            .Select(id => productMap[id])
            .FirstOrDefault(p => !p.IsAvailable);
        if (unavailableProduct != null)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "PRODUCT_UNAVAILABLE",
                $"Sản phẩm '{unavailableProduct.Name}' hiện đang ngừng bán.");
        }

        var restaurantIds = products.Select(p => p.RestaurantId).Distinct().ToList();
        if (restaurantIds.Count > 1)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "MIXED_RESTAURANTS",
                "Không thể đặt món từ nhiều quán trong cùng một đơn hàng.");
        }

        var restaurantId = restaurantIds[0];
        var restaurant = await _restaurantRepository.GetByIdAsync(restaurantId);
        if (restaurant == null)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "RESTAURANT_NOT_CONFIGURED",
                "Cửa hàng chưa được cấu hình.");
        }

        if (restaurant.ApplicationStatus != RestaurantApplicationStatus.Approved)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "RESTAURANT_UNAVAILABLE",
                "Cửa hàng hiện chưa sẵn sàng nhận đơn.");
        }

        if (!restaurant.IsOpen)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>(
                "RESTAURANT_CLOSE",
                restaurant.ClosingMessage ?? "Quán tạm nghỉ.");
        }

        // Resolve modifiers & merge lines with identical (ProductId, ModifierSignature)
        var mergedLines = new Dictionary<(Guid ProductId, string Signature), CreateOrderItemDto>();
        var orderedKeys = new List<(Guid ProductId, string Signature)>();

        foreach (var entry in request.Items)
        {
            var product = productMap[entry.ProductId];
            var unitPrice = product.Price;
            var unitCost = product.CostPrice;
            var signature = string.Empty;
            var snapshots = new List<SelectedModifierSnapshotDto>();

            if (_modifierResolver is not null)
            {
                var modResult = await _modifierResolver.ResolveAndPriceAsync(product, entry.ModifierOptionIds);
                if (!modResult.IsSuccess || modResult.Data is null)
                {
                    return Result<CreateOrderResponseDto>.Failure(
                        modResult.ErrorCode ?? "MODIFIER_INVALID",
                        modResult.Message ?? "Tùy chọn món không hợp lệ.",
                        modResult.StatusCode);
                }

                unitPrice = modResult.Data.EffectiveUnitPrice;
                unitCost = modResult.Data.EffectiveUnitCost;
                signature = modResult.Data.ModifierSignature;
                snapshots = modResult.Data.Snapshots.ToList();
            }

            var key = (product.Id, signature);
            if (mergedLines.TryGetValue(key, out var existing))
            {
                existing.Quantity += entry.Quantity;
            }
            else
            {
                var mainImage = product.ProductImages
                    .OrderByDescending(img => img.IsMain)
                    .ThenBy(img => img.DisplayOrder)
                    .Select(img => img.ImageUrl)
                    .FirstOrDefault() ?? string.Empty;

                mergedLines[key] = new CreateOrderItemDto
                {
                    ProductId = product.Id,
                    ProductName = product.Name,
                    ProductImage = mainImage,
                    Quantity = entry.Quantity,
                    UnitPrice = unitPrice,
                    UnitCostSnapshot = unitCost,
                    Modifiers = snapshots
                };
                orderedKeys.Add(key);
            }
        }

        var items = orderedKeys.Select(k => mergedLines[k]).ToList();

        return await CreateOrderInternalAsync(
            customerId,
            request.AddressId,
            restaurantId,
            items,
            request.Note,
            request.ShippingService,
            request.PaymentMethod,
            request.VoucherCode);
    }

    public async Task<Result<ShippingFeeResponseDto>> CalculateShippingFeeAsync(
        Guid addressId,
        Guid restaurantId,
        decimal subtotal,
        string serviceType = "Standard")
    {
        if (!IsSupportedShippingService(serviceType))
            return HttpErrors.BadRequest<ShippingFeeResponseDto>("UNKNOWN_SERVICE", "Kiểu giao hàng không được hỗ trợ.");

        var est = await _shippingEstimation.EstimateAsync(
        addressId, restaurantId, serviceType, subtotal, itemCount: 1);

        if (!est.IsSuccess)
            return HttpErrors.BadRequest<ShippingFeeResponseDto>(est.ErrorCode ?? "SHIPPING_FEE_ERROR", est.Message ?? "Lỗi khi tính phí vận chuyển");
        if (est.Data == null)
            return HttpErrors.InternalServerError<ShippingFeeResponseDto>("SHIPPING_FEE_ERROR", "Không nhận được dữ liệu phí vận chuyển");
        var platformFee = await GetCurrentPlatformFeeAsync();
        return Result<ShippingFeeResponseDto>.Success(new ShippingFeeResponseDto
        {
            ShippingFee = est.Data.Fee,
            PlatformFee = platformFee,
            Distance = est.Data.Route.DistanceKm,
            EstimatedMinutes = est.Data.Route.DurationMinutes
        });
    }
    private double CalculateDistance(double lat1, double lon1, double lat2, double lon2)
    {
        var R = 6371; //Bán kính trái đất;
        var dLat = (lat1 - lat2) * (Math.PI/180);
        var dLon = (lon1 - lon2) * (Math.PI/180);
        var a = Math.Sin(dLat/2) * Math.Sin(dLat/2)
            + Math.Cos(lat1* Math.PI/180)*Math.Cos(lat2* Math.PI/180) 
            * Math.Sin(dLon/2)*Math.Sin(dLon/2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1-a));
        var d = R * c;
        return d *1.2; //Giả sử hệ số đường bộ là 1.2
    }
    private string GenerateOrderCode() => $"FD{DateTime.UtcNow.Ticks}";
    private static bool IsSupportedShippingService(string? serviceType) =>
        string.Equals(serviceType, "Standard", StringComparison.OrdinalIgnoreCase)
        || string.Equals(serviceType, "Express", StringComparison.OrdinalIgnoreCase);

    private async Task<Result<CreateOrderResponseDto>> CreateOrderInternalAsync(
        Guid customerId, Guid addressId,
        Guid restaurantId,
        List<CreateOrderItemDto> items,
        string? note,
        string shippingService,
        PaymentMethod paymentMethod,
        string? voucherCode = null)
    {
        if(!_paymentGatewayResolver.IsSupported(paymentMethod))
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("PAYMENT_METHOD_UNAVAILABLE", $"Phương thức thanh toán '{paymentMethod}' hiện chưa được hỗ trợ.");
        }

        if (!IsSupportedShippingService(shippingService))
            return HttpErrors.BadRequest<CreateOrderResponseDto>("UNKNOWN_SERVICE", "Kiểu giao hàng không được hỗ trợ.");

        var address = await _addressRepository.GetByIdAsync(addressId);
        if(address == null)
        {
            return HttpErrors.NotFound<CreateOrderResponseDto>("ADDRESS_NOT_FOUND", "Không tìm thấy địa chỉ");
        }
        var restaurant = await _restaurantRepository.GetByIdAsync(restaurantId);
        if(restaurant== null)
        {
            return HttpErrors.BadRequest<CreateOrderResponseDto>("RESTAURANT_NOT_CONFIGURED", "Cửa hàng chưa được cấu hình.");
        }
        var subtotal = items.Sum(i => i.UnitPrice * i.Quantity);
        var est = await _shippingEstimation.EstimateAsync(addressId, restaurantId, shippingService, subtotal, items.Count);
        if (!est.IsSuccess)
            return HttpErrors.BadRequest<CreateOrderResponseDto>(est.ErrorCode ?? "SHIPPING_FEE_ERROR", est.Message ?? "Lỗi khi tính phí vận chuyển");
        if (est.Data == null)
            return HttpErrors.InternalServerError<CreateOrderResponseDto>("SHIPPING_FEE_ERROR", "Không nhận được dữ liệu phí vận chuyển");
        var estimatedDeliveryTime = DateTime.UtcNow.AddMinutes(
            est.Data.Route.DurationMinutes + 10 + Math.Max(0, items.Count - 1) * 2);

        var platformFee = await GetCurrentPlatformFeeAsync();
        var order = new Order()
        {
            CustomerId = customerId,
            Note = note,
            RestaurantId = restaurantId,
            Subtotal = subtotal,
            ShippingFee = est.Data.Fee,
            PlatformFee = platformFee,
            TotalAmount = subtotal + est.Data.Fee + platformFee,
            CreatedAt = DateTime.UtcNow,
            OrderCode = GenerateOrderCode(),
            ReceiverName = address.ReceiverName,
            ShippingAddress = address.FullAddress,
            ShippingLatitude = address.Latitude,
            ShippingLongitude = address.Longitude,
            ReceiverPhone = address.PhoneNumber,
        };
        foreach(var item in items)
        {
            var orderItem = new OrderItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                UnitCostSnapshot = item.UnitCostSnapshot,
                ProductImage = item.ProductImage,
                ProductName = item.ProductName,
            };

            foreach (var mod in item.Modifiers)
            {
                orderItem.Modifiers.Add(new OrderItemModifier
                {
                    OrderItemId = orderItem.Id,
                    ModifierOptionId = mod.ModifierOptionId,
                    GroupNameSnapshot = mod.GroupName,
                    OptionNameSnapshot = mod.OptionName,
                    PriceDeltaSnapshot = mod.PriceDelta,
                    CostDeltaSnapshot = mod.CostDelta
                });
            }

            order.OrderItems.Add(orderItem);
        }
        order.OrderDetail = new OrderDetail
        {
            OrderId = order.Id,
            Status = OrderStatus.Pending,
            PaymentMethod = paymentMethod,
            PaymentStatus = PaymentStatus.Unpaid,
            EstimatedDeliveryTime = estimatedDeliveryTime
        };
        order.OrderStatusHistories.Add(new OrderStatusHistory()
        {
          OrderId = order.Id,
          ChangeByUserId = customerId,
          Status = OrderStatus.Pending,
          ChangedAt = DateTime.UtcNow,
          ActionBy = OrderActionBy.Customer,
          Note = "Bạn đã tạo đơn hàng."

        });

        var gateway = _paymentGatewayResolver.GetGateway(paymentMethod);
        var requiresTransaction = !string.IsNullOrWhiteSpace(voucherCode)
            || gateway.RequiresTransaction;

        await using var transaction = requiresTransaction
            ? await _unitOfWork.BeginTransactionIfNotExistsAsync()
            : null;

        if (!string.IsNullOrWhiteSpace(voucherCode))
        {
            if (_voucherService is null)
            {
                if (transaction is not null) await transaction.RollbackAsync();
                return HttpErrors.BadRequest<CreateOrderResponseDto>("VOUCHER_UNAVAILABLE", "Hệ thống khuyến mãi chưa sẵn sàng.");
            }

            var applied = await _voucherService.ReserveAndApplyForOrderAsync(
                customerId,
                order.Id,
                voucherCode,
                restaurantId,
                subtotal,
                est.Data.Fee);
            if (!applied.IsSuccess || applied.Data is null)
            {
                if (transaction is not null) await transaction.RollbackAsync();
                return Result<CreateOrderResponseDto>.Failure(
                    applied.ErrorCode ?? "VOUCHER_INVALID",
                    applied.Message ?? "Không thể áp dụng mã khuyến mãi.",
                    applied.StatusCode);
            }

            order.VoucherId = applied.Data.VoucherId;
            order.VoucherCode = applied.Data.VoucherCode;
            order.FoodDiscountAmount = applied.Data.FoodDiscountAmount;
            order.ShippingDiscountAmount = applied.Data.ShippingDiscountAmount;
            order.TotalAmount = Math.Max(
                0m,
                (order.Subtotal - order.FoodDiscountAmount) + (order.ShippingFee - order.ShippingDiscountAmount) + order.PlatformFee);
        }

        if (gateway.RequiresTransaction)
        {
            // Persist order inside the uncommitted transaction first so synchronous payment strategies
            // (e.g. internal Wallet) can reference OrderId via FK and roll back atomically on failure.
            await _orderRepository.AddAsync(order);
            await _unitOfWork.SaveChangesAsync();
        }

        var paymentResult = await gateway.ExecuteAsync(order, _httpContextAccessor.HttpContext);
        if (!paymentResult.IsSuccess || paymentResult.Data is null)
        {
            if (transaction is not null) await transaction.RollbackAsync();
            return Result<CreateOrderResponseDto>.Failure(
                paymentResult.ErrorCode ?? "PAYMENT_FAILED",
                paymentResult.Message ?? "Thanh toán thất bại.",
                paymentResult.StatusCode);
        }

        order.OrderDetail.PaymentStatus = paymentResult.Data.PaymentStatus;
        var paymentUrl = paymentResult.Data.PaymentUrl;

        if (!gateway.RequiresTransaction)
        {
            await _orderRepository.AddAsync(order);
        }

        await _unitOfWork.SaveChangesAsync();

        if (transaction is not null)
            await transaction.CommitAsync();

        var isAwaitingOnlinePayment = IsAwaitingOnlinePayment(order);
        try
    {
        var admins = await _userRepository.GetUsersByRoleAsync("admin");
        foreach (var admin in admins)
        {
            await _notificationService.CreateNotificationAsync(admin.Id, new NotificationRequest
            {
                Title = isAwaitingOnlinePayment ? "Đơn hàng mới (Chờ thanh toán VNPAY)" : "Đơn hàng mới",
                Message = isAwaitingOnlinePayment
                    ? $"Khách hàng vừa tạo đơn #{order.OrderCode} (chờ thanh toán VNPAY trong {_vnPayPaymentTimeoutMinutes} phút). Tổng tiền: {order.TotalAmount:N0} VND"
                    : $"Khách hàng vừa đặt đơn #{order.OrderCode}. Tổng tiền: {order.TotalAmount:N0} VND",
                Type = (int)NotificationType.ORDER,
                Link = "/admin/orders"
            });
        }

        // Chỉ thông báo quán ngay đối với COD / Ví đã trừ tiền.
        // Đơn VNPAY chưa thanh toán sẽ chỉ đẩy sang quán sau khi ProcessVnPayPaymentAsync xác nhận Paid.
        if (!isAwaitingOnlinePayment)
        {
            var restaurantRecipientIds = await _restaurantRepository.GetNotificationRecipientIdsAsync(restaurantId);
            foreach (var recipientId in restaurantRecipientIds)
            {
                await _notificationService.CreateNotificationAsync(recipientId, new NotificationRequest
                {
                    Title = "Đơn hàng mới cần xử lý",
                    Message = $"Khách hàng vừa đặt đơn #{order.OrderCode}. Tổng tiền: {order.TotalAmount:N0} VND",
                    Type = (int)NotificationType.ORDER,
                    Link = "/restaurant/orders"
                });
            }
        }
    }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to send order-created notifications for OrderId={OrderId}, OrderCode={OrderCode}",
                order.Id,
                order.OrderCode);
        }

        return Result<CreateOrderResponseDto>.Success(new CreateOrderResponseDto
        {
            OrderCode = order.OrderCode,
            OrderId = order.Id,
            Status = order.OrderDetail.Status,
            Subtotal = order.Subtotal,
            FoodDiscountAmount = order.FoodDiscountAmount,
            ShippingDiscountAmount = order.ShippingDiscountAmount,
            VoucherCode = order.VoucherCode,
            TotalAmount = order.TotalAmount,
            ShippingFee = order.ShippingFee,
            PlatformFee = order.PlatformFee,
            EstimatedDeliveryTime = estimatedDeliveryTime,
            PaymentUrl = paymentUrl
        });
    }
    public async Task<Result<PagedResponse<OrderHistoryItemResponse>>> GetMyOrderAsync(Guid customerId, int page, int pageSize)
    {
        pageSize = pageSize > 100 ? 100 : pageSize < 1 ? 10 : pageSize;
        page = page < 1 ? 1 : page;
        var order = await _orderRepository.GetMyOrderAsync(customerId,page,pageSize);
        foreach (var item in order)
        {
            item.PaymentExpiresAt = ComputePaymentExpiresAt(
                item.CreatedAt,
                item.CurrentStatus,
                item.PaymentMethod,
                item.PaymentStatus);
        }
        var totalCount = await _orderRepository.GetTotalCountAsync(customerId);
        var responseMeta = new PaginationMeta(
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: (int)Math.Ceiling((double)totalCount / pageSize)
        );
        var pageResponse = new PagedResponse<OrderHistoryItemResponse>(
            Data: order,
            Meta: responseMeta
        );
        return Result<PagedResponse<OrderHistoryItemResponse>>.Success(pageResponse);
    }
    public async Task<Result<OrderDetailResponse>> GetOrderDetailAsync(Guid userId, List<string> roles, Guid orderId)
    {   
        try
        {
            var order = await _orderRepository.GetOrderDetailAsync(orderId);
            if(order == null)
            {
                return HttpErrors.NotFound<OrderDetailResponse>("ORDER__NOT_FOUND", "Không tìm thấy đơn hàng này");
            }
            bool isAdmin = roles.Contains("Admin");
            bool isOwner = order.CustomerId == userId;
            if (!isAdmin && !isOwner)
            {
                return HttpErrors.Forbidden<OrderDetailResponse>("ORDER__FORBIDDEN", "Bạn không có quyền xem đơn hàng này");
            }
            
            // Check if OrderDetail exists
            if (order.OrderDetail == null)
            {
                return HttpErrors.NotFound<OrderDetailResponse>("ORDER_DETAIL_NOT_FOUND", "Thông tin chi tiết đơn hàng không tồn tại");
            }
            
            var response = new OrderDetailResponse
            {
                CustomerId = order.CustomerId,
                CustomerEmail = order.Customer?.Email ?? "",
                CustomerName = order.Customer?.FullName ?? "",
                OrderId = order.Id,
                OrderCode = order.OrderCode,
                CreatedAt = order.CreatedAt,
                ShippingAddress  = order.ShippingAddress,
                ReceiverName  = order.ReceiverName,
                ReceiverPhone  = order.ReceiverPhone,
                ShippingFee = order.ShippingFee,
                PlatformFee = order.PlatformFee,
                EstimatedDeliveryTime  = order.OrderDetail.EstimatedDeliveryTime,
                ActualDeliveryTime = order.OrderDetail.ActualDeliveryTime,
                PaymentMethod = order.OrderDetail.PaymentMethod,
                PaymentStatus = order.OrderDetail.PaymentStatus,
                PaymentExpiresAt = ComputePaymentExpiresAt(
                    order.CreatedAt,
                    order.OrderDetail.Status,
                    order.OrderDetail.PaymentMethod,
                    order.OrderDetail.PaymentStatus),
                CurrentStatus =order.OrderDetail.Status,
                CancelReason = order.OrderDetail.CancelReason,
                Subtotal = order.Subtotal,
                FoodDiscountAmount = order.FoodDiscountAmount,
                ShippingDiscountAmount = order.ShippingDiscountAmount,
                VoucherCode = order.VoucherCode,
                TotalAmount = order.TotalAmount,
            };
        foreach(var item in order.OrderItems)
        {
            response.Items.Add(new OrderItemResponse
            {
                OrderItemId = item.Id,
                ProductId = item.ProductId,
                ProductName = item.ProductName ?? string.Empty,
                ProductImage  = item.ProductImage ?? string.Empty,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice,
                TotalPrice = item.UnitPrice * item.Quantity,
                IsRemoved = item.IsRemoved,
                IsReviewed = item.Review != null,
                RemoveReason = item.RemoveReason ?? string.Empty,
                Modifiers = item.Modifiers
                    .Select(m => new SelectedModifierSnapshotDto
                    {
                        ModifierOptionId = m.ModifierOptionId,
                        GroupName = m.GroupNameSnapshot,
                        OptionName = m.OptionNameSnapshot,
                        PriceDelta = m.PriceDeltaSnapshot,
                        CostDelta = null
                    })
                    .ToList()
            });
        }
        foreach(var history in order.OrderStatusHistories.OrderBy(history => history.ChangedAt))
        {
            response.StatusHistories.Add(new OrderStatusHistoryResponse
            {
                Status = history.Status,
                ChangedAt = history.ChangedAt,
                ChangedBy  = history.ChangeByUser != null
                    ? history.ChangeByUser.FullName
                    : "System",
                Note  = history.Note ?? string.Empty,
            });
        }
        return Result<OrderDetailResponse>.Success(response);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to retrieve order detail for OrderId={OrderId}, UserId={UserId}",
                orderId,
                userId);
            return HttpErrors.InternalServerError<OrderDetailResponse>("ORDER_ERROR", "Không thể tải chi tiết đơn hàng.");
        }
    }   
    public async Task<Result> CancelOrderByCustomerAsync(Guid userId,Guid orderId, CancelOrderRequestDto request)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 300)
            return HttpErrors.BadRequest("INVALID_CANCEL_REASON", "Vui lòng nhập lý do hủy từ 1 đến 300 ký tự.");

        var order = await _orderRepository.GetOrderById(orderId);
        if(order == null)
        {
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");
        }
        if (order.OrderDetail.Status != OrderStatus.Pending && 
            order.OrderDetail.Status != OrderStatus.Confirmed &&
            order.OrderDetail.Status != OrderStatus.WaitingCustomerDecision)
        {
            return HttpErrors.BadRequest("ORDER_CANNOT_CANCEL", "Đơn hàng đã được chế biến hoặc đang giao, không thể hủy.");
        }
        if (order.CustomerId != userId)
        {
            return HttpErrors.Forbidden("ORDER_FORBIDDEN", "Bạn không có quyền huỷ đơn hàng này");
        }

        var wasAwaitingOnlinePayment = IsAwaitingOnlinePayment(order);

        return await ApplyTransitionAsync(
            order,
            OrderAction.CancelByCustomer,
            ActorRole.Customer,
            userId,
            reason,
            beforeSave: currentOrder =>
            {
                currentOrder.OrderDetail.CancelledByUserId = userId;
                currentOrder.OrderDetail.CancelReason = reason;
            },
            onSuccess: async currentOrder =>
            {
                var admins = await _userRepository.GetUsersByRoleAsync("admin");
                foreach (var admin in admins)
                {
                    await CreateRequiredNotificationAsync(admin.Id, new NotificationRequest
                    {
                        Title = "Khách hàng hủy đơn hàng",
                        Message = $"Khách hàng đã hủy đơn #{currentOrder.OrderCode}. Lý do: {reason}",
                        Type = (int)NotificationType.ORDER,
                        Link = "/admin/orders"
                    });
                }

                if (!wasAwaitingOnlinePayment)
                {
                    await NotifyRestaurantUsersAsync(currentOrder.RestaurantId, new NotificationRequest
                    {
                        Title = "Khách hàng đã hủy đơn",
                        Message = $"Khách hàng đã hủy đơn #{currentOrder.OrderCode}. Lý do: {reason}",
                        Type = (int)NotificationType.ORDER,
                        Link = "/restaurant/orders"
                    });
                }
                await NotifyAssignedShipperAsync(
                    currentOrder,
                    "Đơn hàng đã bị hủy",
                    $"Đơn #{currentOrder.OrderCode} đã bị khách hàng hủy. Lý do: {reason}");
            },
            transactionalSideEffects: true);
    }
        public async Task<Result> RespondToProposalAsync(Guid customerId, Guid orderId, OrderProposalResponseDto request)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null || order.CustomerId != customerId)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng");

        if (request.IsAccepted)
        {
            // Nhánh 1: Khách đồng ý → Confirmed (hoặc Cancelled nếu hết món)
            var itemsToRemove = order.OrderItems.Where(oi => oi.IsRemoved).ToList();
            foreach (var item in itemsToRemove)
                order.OrderItems.Remove(item);

            if (!order.OrderItems.Any())
            {
                return await ApplyTransitionAsync(
                    order,
                    action: OrderAction.CancelByCustomer,
                    actor: ActorRole.Customer,
                    actorUserId: customerId,
                    historyNote: "Hủy tự động do không còn món nào khả dụng.",
                    beforeSave: currentOrder =>
                    {
                        currentOrder.OrderDetail.CancelledByUserId = customerId;
                        currentOrder.OrderDetail.CancelReason = "Đơn hàng không còn món nào khả dụng.";
                    },
                    onSuccess: async o =>
                    {
                        await NotifyRestaurantUsersAsync(o.RestaurantId, new NotificationRequest
                        {
                            Title = "Đơn hàng bị hủy",
                            Message = $"Đơn #{o.OrderCode} bị hủy do không còn món nào khả dụng.",
                            Type = (int)NotificationType.ORDER,
                            Link = "/restaurant/orders"
                        });
                    });
            }

            // Còn món → Confirmed
            order.Subtotal = order.OrderItems.Sum(oi => oi.Quantity * oi.UnitPrice);
            if (_voucherService is not null)
                await _voucherService.RecalculateForOrderAsync(order);
            order.TotalAmount = Math.Max(
                0m,
                (order.Subtotal - order.FoodDiscountAmount) + (order.ShippingFee - order.ShippingDiscountAmount) + order.PlatformFee);

            var proposalResult = await ApplyTransitionAsync(
                order,
                action: OrderAction.AcceptProposal,
                actor: ActorRole.Customer,
                actorUserId: customerId,
                historyNote: request.Note ?? "Khách hàng đồng ý với thay đổi của nhà hàng.",
                onSuccess: async o =>
                {
                    await CreateRequiredNotificationAsync(o.CustomerId, new NotificationRequest
                    {
                        Title = "Đang tìm shipper cho đơn hàng",
                        Message = $"Đơn hàng #{o.OrderCode} đã được xác nhận. Đang tìm shipper trong lúc nhà hàng chuẩn bị món.",
                        Type = (int)NotificationType.DELIVERY,
                        Link = "/account?tab=orders"
                    });
                    await NotifyRestaurantUsersAsync(o.RestaurantId, new NotificationRequest
                    {
                        Title = "Khách hàng xác nhận đơn hàng",
                        Message = $"Khách hàng đã xác nhận thay đổi món trong đơn #{o.OrderCode}.",
                        Type = (int)NotificationType.ORDER,
                        Link = "/restaurant/orders"
                    });
                },
                transactionalSideEffects: true);

            if (proposalResult.IsSuccess)
                await TryTriggerImmediateOfferAsync(order.Id);

            return proposalResult;
        }
        else
        {
            var reason = string.IsNullOrWhiteSpace(request.Note)
                ? "Khách hàng hủy đơn vì không đồng ý với thay đổi món của nhà hàng."
                : request.Note.Trim();
            return await ApplyTransitionAsync(
                order,
                action: OrderAction.RejectProposal,
                actor: ActorRole.Customer,
                actorUserId: customerId,
                historyNote: reason,
                beforeSave: currentOrder =>
                {
                    currentOrder.OrderDetail.CancelledByUserId = customerId;
                    currentOrder.OrderDetail.CancelReason = reason;
                },
                onSuccess: async o =>
                {
                    await NotifyRestaurantUsersAsync(o.RestaurantId, new NotificationRequest
                    {
                        Title = "Khách hàng từ chối đề xuất",
                        Message = $"Khách hàng đã từ chối đề xuất cho đơn #{o.OrderCode}.",
                        Type = (int)NotificationType.ORDER,
                        Link = "/restaurant/orders"
                    });
                });
        }
    }

    public async Task<Result<PagedResponse<OrderAdminSummaryResponse>>> GetOrderAdminAsync(OrderFilterModel filter)
    {
        var pageSize = filter.PageSize > 100 ? 100 : filter.PageSize < 1 ? 10 : filter.PageSize;
        var page = filter.Page < 1 ? 1 : filter.Page;
        var (items, totalCount) = await _orderRepository.GetAdminOrdersAsync(filter, page, pageSize);
        var responseMeta = new PaginationMeta(
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: (int)Math.Ceiling((double)totalCount / pageSize)
        );   
        var pageResponse = new PagedResponse<OrderAdminSummaryResponse>(
            Data: items,
            Meta: responseMeta
        );  
        return Result<PagedResponse<OrderAdminSummaryResponse>>.Success(pageResponse);
    }
    public async Task<Result> ConfirmOrderAsync(Guid userId, Guid orderId, int? prepMinutes = null)
    {
        if (prepMinutes is <= 0)
            return HttpErrors.BadRequest("INVALID_PREP_MINUTES", "Thời gian chuẩn bị phải lớn hơn 0.");

        var order = await _orderRepository.GetOrderById(orderId);
        if(order == null)
        {
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");
        }
        var actorRole = await ResolveActorRoleAsync(userId);
        if(actorRole is null)
        {
            return HttpErrors.Forbidden("FORBIDDEN", "Không xác định được vai trò.");
        }
        if (actorRole.Value.IsRestaurantSide()
            && !await IsUserInRestaurantAsync(userId, order.RestaurantId, actorRole.Value))
        {
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không có quyền thực hiện hành động này.");
        }
        if (IsAwaitingOnlinePayment(order))
        {
            return HttpErrors.BadRequest(
                "PAYMENT_PENDING",
                "Đơn hàng VNPAY chưa được thanh toán. Vui lòng chờ khách hàng hoàn tất thanh toán.");
        }
        var confirmResult = await ApplyTransitionAsync(
            order,
            action: OrderAction.Confirm,
            actor: actorRole.Value,
            actorUserId: userId,
            historyNote: "Nhà hàng đã xác nhận đơn hàng.",
            beforeSave: currentOrder =>
            {
                if (prepMinutes.HasValue)
                    currentOrder.OrderDetail.PrepMinutes = prepMinutes.Value;
            },
            onSuccess: async o =>
            {
                await CreateRequiredNotificationAsync(o.CustomerId, new NotificationRequest
                {
                    Title = "Đơn hàng được xác nhận",
                    Message = $"Đơn hàng #{o.OrderCode} đã được xác nhận. Đang tìm shipper trong lúc nhà hàng chuẩn bị món.",
                    Type = (int)NotificationType.ORDER,
                    Link = "/account?tab=orders"
                });
            },
            transactionalSideEffects: true
        );

        if (confirmResult.IsSuccess)
            await TryTriggerImmediateOfferAsync(order.Id);

        return confirmResult;
    }
    public async Task<Result> OutOfStockAsync(Guid adminId, Guid orderId, OutOfStockRequest request)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if(order == null)
        { 
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");
        }
        if (order.OrderDetail.Status != OrderStatus.Pending)
            return HttpErrors.BadRequest("INVALID_STATUS", $"Không thể báo hết món ở trạng thái {order.OrderDetail.Status}.");
        if (IsAwaitingOnlinePayment(order))
            return HttpErrors.BadRequest("PAYMENT_PENDING", "Đơn hàng VNPAY chưa được thanh toán.");

        var requestedIds = request.RemovedProductIds?.Where(id => id != Guid.Empty).ToHashSet()
            ?? new HashSet<Guid>();
        if (requestedIds.Count == 0)
            return HttpErrors.BadRequest("NO_ITEMS_SELECTED", "Hãy chọn ít nhất một món đã hết hàng.");

        var itemsToRemove = order.OrderItems
            .Where(item => !item.IsRemoved && requestedIds.Contains(item.ProductId))
            .ToList();
        if (!requestedIds.IsSubsetOf(itemsToRemove.Select(item => item.ProductId).ToHashSet()))
            return HttpErrors.BadRequest("INVALID_ORDER_ITEMS", "Danh sách món không hợp lệ với đơn hàng này.");

        var removedNames = string.Join(", ", itemsToRemove.Select(item => item.ProductName).Distinct());
        var reason = string.IsNullOrWhiteSpace(request.Note)
            ? $"Admin báo hết món: {removedNames}."
            : request.Note.Trim();
        var remainingItems = order.OrderItems
            .Where(item => !item.IsRemoved && !requestedIds.Contains(item.ProductId))
            .ToList();

        if (remainingItems.Count == 0)
        {
            var cancelReason = $"Đơn hàng bị hủy vì tất cả món đều hết hàng ({removedNames}).";
            return await ApplyTransitionAsync(
                order,
                OrderAction.CancelByAdmin,
                ActorRole.Admin,
                adminId,
                cancelReason,
                beforeSave: currentOrder =>
                {
                    currentOrder.OrderDetail.CancelledByUserId = adminId;
                    currentOrder.OrderDetail.CancelReason = cancelReason;
                    foreach (var item in itemsToRemove)
                    {
                        item.IsRemoved = true;
                        item.RemoveReason = "Hết món";
                    }
                },
                onSuccess: async currentOrder =>
                {
                    await CreateRequiredNotificationAsync(currentOrder.CustomerId, new NotificationRequest
                    {
                        Title = "Đơn hàng đã bị hủy",
                        Message = $"Đơn hàng #{currentOrder.OrderCode} đã bị hủy vì tất cả món đều hết hàng.",
                        Type = (int)NotificationType.ORDER,
                        Link = "/account?tab=orders"
                    });
                    await NotifyRestaurantUsersAsync(currentOrder.RestaurantId, new NotificationRequest
                    {
                        Title = "Đơn hàng đã bị hủy",
                        Message = $"Đơn hàng #{currentOrder.OrderCode} đã bị admin hủy vì tất cả món đều hết hàng.",
                        Type = (int)NotificationType.ORDER,
                        Link = "/restaurant/orders"
                    });
                },
                transactionalSideEffects: true);
        }

        return await ApplyTransitionAsync(
            order,
            OrderAction.ReportOutOfStock,
            ActorRole.Admin,
            adminId,
            reason,
            beforeSave: currentOrder =>
            {
                foreach (var item in itemsToRemove)
                {
                    item.IsRemoved = true;
                    item.RemoveReason = reason;
                }
            },
            onSuccess: async currentOrder =>
            {
                await CreateRequiredNotificationAsync(currentOrder.CustomerId, new NotificationRequest
                {
                    Title = "Nhà hàng báo món hết hàng",
                    Message = $"{removedNames} hiện không có sẵn. Vui lòng xác nhận tiếp tục với các món còn lại hoặc hủy đơn.",
                    Type = (int)NotificationType.ORDER,
                    Link = "/account?tab=orders"
                });
            },
            transactionalSideEffects: true);
    }

    public async Task<Result> ReportOutOfStockByRestaurantAsync(
        Guid userId,
        Guid orderId,
        OutOfStockRequest request)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var actor = await ResolveActorRoleAsync(userId);
        if (actor is not (ActorRole.RestaurantOwner or ActorRole.RestaurantStaff))
            return HttpErrors.Forbidden("FORBIDDEN", "Chỉ nhà hàng mới có thể báo món hết hàng.");

        if (!await IsUserInRestaurantAsync(userId, order.RestaurantId, actor.Value))
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không thuộc nhà hàng của đơn hàng này.");

        if (IsAwaitingOnlinePayment(order))
            return HttpErrors.BadRequest("PAYMENT_PENDING", "Đơn hàng VNPAY chưa được thanh toán.");

        var requestedIds = request.RemovedProductIds?.Where(id => id != Guid.Empty).ToHashSet();
        if (requestedIds == null || requestedIds.Count == 0)
            return HttpErrors.BadRequest("NO_ITEMS_SELECTED", "Hãy chọn ít nhất một món đã hết hàng.");

        var itemsToRemove = order.OrderItems
            .Where(item => !item.IsRemoved && requestedIds.Contains(item.ProductId))
            .ToList();
        var availableIds = itemsToRemove.Select(item => item.ProductId).ToHashSet();
        if (!requestedIds.IsSubsetOf(availableIds))
            return HttpErrors.BadRequest("INVALID_ORDER_ITEMS", "Danh sách món không hợp lệ với đơn hàng này.");

        var removedNames = string.Join(", ", itemsToRemove.Select(item => item.ProductName).Distinct());
        var note = string.IsNullOrWhiteSpace(request.Note)
            ? $"Nhà hàng báo hết món: {removedNames}."
            : request.Note.Trim();

        var remainingItems = order.OrderItems
            .Where(item => !item.IsRemoved && !requestedIds.Contains(item.ProductId))
            .ToList();

        // Nếu tất cả các món trong đơn đều hết -> Trực tiếp hủy đơn
        if (remainingItems.Count == 0)
        {
            var cancelReason = $"Nhà hàng hết toàn bộ món trong đơn ({removedNames}).";
            return await ApplyTransitionAsync(
                order,
                action: OrderAction.CancelByRestaurant,
                actor: actor.Value,
                actorUserId: userId,
                historyNote: cancelReason,
                beforeSave: currentOrder =>
                {
                    currentOrder.OrderDetail.CancelledByUserId = userId;
                    currentOrder.OrderDetail.CancelReason = cancelReason;
                    foreach (var item in itemsToRemove)
                    {
                        item.IsRemoved = true;
                        item.RemoveReason = "Hết món";
                    }
                },
                onSuccess: async currentOrder =>
                {
                    await CreateRequiredNotificationAsync(currentOrder.CustomerId, new NotificationRequest
                    {
                        Title = "Đơn hàng đã bị hủy",
                        Message = $"Đơn hàng #{currentOrder.OrderCode} đã bị nhà hàng hủy do hết toàn bộ món ({removedNames}).",
                        Type = (int)NotificationType.ORDER,
                        Link = "/account?tab=orders"
                    });
                    await NotifyAssignedShipperAsync(
                        currentOrder,
                        "Đơn hàng đã bị hủy",
                        $"Đơn #{currentOrder.OrderCode} đã bị nhà hàng hủy do hết toàn bộ món.");
                    var admins = await _userRepository.GetUsersByRoleAsync("admin");
                    foreach (var admin in admins)
                    {
                        await CreateRequiredNotificationAsync(admin.Id, new NotificationRequest
                        {
                            Title = "Nhà hàng hủy đơn do hết món",
                            Message = $"Đơn #{currentOrder.OrderCode} bị hủy vì toàn bộ món đã hết hàng.",
                            Type = (int)NotificationType.ORDER,
                            Link = "/admin/orders"
                        });
                    }
                },
                transactionalSideEffects: true);
        }

        return await ApplyTransitionAsync(
            order,
            action: OrderAction.ReportOutOfStock,
            actor: actor.Value,
            actorUserId: userId,
            historyNote: note,
            beforeSave: currentOrder =>
            {
                foreach (var item in itemsToRemove)
                {
                    item.IsRemoved = true;
                    item.RemoveReason = note;
                }
            },
            onSuccess: async currentOrder =>
            {
                await CreateRequiredNotificationAsync(currentOrder.CustomerId, new NotificationRequest
                {
                    Title = "Nhà hàng báo món hết hàng",
                    Message = $"{removedNames} hiện không có sẵn. Vui lòng xác nhận tiếp tục với các món còn lại hoặc hủy đơn.",
                    Type = (int)NotificationType.ORDER,
                    Link = "/account?tab=orders"
                });
            },
            transactionalSideEffects: true);
    }

    //chuyển trạng thái qua preparing
    public async Task<Result> StartPreparingAsync(Guid userId, Guid orderId)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
        {
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");
        }
        var actorRole = await ResolveActorRoleAsync(userId);
        if (actorRole is null || !actorRole.Value.IsRestaurantSide())
        {
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không có quyền thực hiện hành động này.");
        }
        if (!await IsUserInRestaurantAsync(userId, order.RestaurantId, actorRole.Value))
        {
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không thuộc nhà hàng này.");            
        }
        if (IsAwaitingOnlinePayment(order))
        {
            return HttpErrors.BadRequest("PAYMENT_PENDING", "Đơn hàng VNPAY chưa được thanh toán.");
        }
        return await ApplyTransitionAsync(
            order,
            action: OrderAction.StartPreparing,
            actor: actorRole.Value,
            actorUserId: userId,
            historyNote: "Nhà hàng bắt đầu chế biến món ăn.",
            onSuccess: async o =>
            {
                await _notificationService.CreateNotificationAsync(o.CustomerId, new NotificationRequest
                {
                    Title = "Đơn hàng đang được chế biến",
                    Message = $"Đơn hàng #{o.OrderCode} của bạn đang được nhà hàng chế biến. Vui lòng chờ...",
                    Type = (int)NotificationType.ORDER,
                    Link = "/account?tab=orders"
                });
            }  
        );
    }
    //Nấu xong và sẵn sang cho shipper lấy hàng
    public async Task<Result> MarkAsReadyAsync(Guid userId, Guid orderId)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var actorRole = await ResolveActorRoleAsync(userId);
        if (actorRole is null || !actorRole.Value.IsRestaurantSide())
            return HttpErrors.Forbidden("FORBIDDEN", "Chỉ nhà hàng mới được đánh dấu sẵn sàng.");

        if (!await IsUserInRestaurantAsync(userId, order.RestaurantId, actorRole.Value))
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không thuộc nhà hàng này.");

        return await ApplyTransitionAsync(
            order,
            action: OrderAction.MarkReady,
            actor: actorRole.Value,
            actorUserId: userId,
            historyNote: "Món ăn đã sẵn sàng. Chờ Shipper đến lấy.",
            onSuccess: async o =>
            {
                await CreateRequiredNotificationAsync(o.CustomerId, new NotificationRequest
                {
                    Title = "Đơn hàng sẵn sàng giao",
                    Message = $"Đơn hàng #{o.OrderCode} đã sẵn sàng để shipper đến lấy.",
                    Type = (int)NotificationType.DELIVERY,
                    Link = "/account?tab=orders"
                });

                await NotifyAssignedShipperAsync(
                    o,
                    "Món đã sẵn sàng",
                    $"Món của đơn #{o.OrderCode} đã sẵn sàng. Bạn có thể đến quán lấy hàng.");
            },
            transactionalSideEffects: true
        );
    }
     public async Task<Result> CancelOrderByAdminAsync(Guid adminId, Guid orderId, CancelOrderRequestDto request)
    {
         var reason = request.Reason?.Trim();
         if (string.IsNullOrWhiteSpace(reason) || reason.Length > 300)
             return HttpErrors.BadRequest("INVALID_CANCEL_REASON", "Vui lòng nhập lý do hủy từ 1 đến 300 ký tự.");

         var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        return await ApplyTransitionAsync(
            order,
            action: OrderAction.CancelByAdmin,
            actor: ActorRole.Admin,
            actorUserId: adminId,
            historyNote: reason,
            beforeSave: o =>
            {
                o.OrderDetail.CancelledByUserId = adminId;
                o.OrderDetail.CancelReason = reason;
            },
            onSuccess: async o =>
            {
                await CreateRequiredNotificationAsync(o.CustomerId, new NotificationRequest
                {
                    Title = "Đơn hàng đã bị hủy",
                    Message = $"Đơn hàng #{o.OrderCode} đã bị hủy. Lý do: {reason}",
                    Type = (int)NotificationType.ORDER,
                    Link = "/account?tab=orders"
                });

                await NotifyAssignedShipperAsync(
                    o,
                    "Đơn hàng đã bị hủy",
                    $"Đơn #{o.OrderCode} đã bị hủy. Lý do: {reason}");

                await NotifyRestaurantUsersAsync(o.RestaurantId, new NotificationRequest
                {
                    Title = "Đơn hàng đã bị hủy",
                    Message = $"Đơn hàng #{o.OrderCode} đã bị hủy bởi admin.",
                    Type = (int)NotificationType.ORDER,
                    Link = "/restaurant/orders"
                });
            },
            transactionalSideEffects: true);
    }

    public async Task<Result> CancelOrderByRestaurantAsync(Guid userId, Guid orderId, CancelOrderRequestDto request)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 300)
            return HttpErrors.BadRequest("INVALID_CANCEL_REASON", "Vui lòng nhập lý do hủy từ 1 đến 300 ký tự.");

        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        var actorRole = await ResolveActorRoleAsync(userId);
        if (actorRole is null || !actorRole.Value.IsRestaurantSide())
            return HttpErrors.Forbidden("FORBIDDEN", "Chỉ nhà hàng mới được hủy đơn.");

        if (!await IsUserInRestaurantAsync(userId, order.RestaurantId, actorRole.Value))
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không thuộc nhà hàng này.");

        return await ApplyTransitionAsync(
            order,
            action: OrderAction.CancelByRestaurant,
            actor: actorRole.Value,
            actorUserId: userId,
            historyNote: reason,
            beforeSave: o =>
            {
                o.OrderDetail.CancelledByUserId = userId;
                o.OrderDetail.CancelReason = reason;
            },
            onSuccess: async o =>
            {
                await CreateRequiredNotificationAsync(o.CustomerId, new NotificationRequest
                {
                    Title = "Đơn hàng đã bị hủy",
                    Message = $"Đơn hàng #{o.OrderCode} đã bị hủy bởi nhà hàng. Lý do: {reason}",
                    Type = (int)NotificationType.ORDER,
                    Link = "/account?tab=orders"
                });

                await NotifyAssignedShipperAsync(
                    o,
                    "Đơn hàng đã bị hủy",
                    $"Đơn #{o.OrderCode} đã bị nhà hàng hủy. Lý do: {reason}");

                var admins = await _userRepository.GetUsersByRoleAsync("admin");
                foreach (var admin in admins)
                {
                    await CreateRequiredNotificationAsync(admin.Id, new NotificationRequest
                    {
                        Title = "Nhà hàng hủy đơn",
                        Message = $"Nhà hàng đã hủy đơn #{o.OrderCode}. Lý do: {reason}",
                        Type = (int)NotificationType.ORDER,
                        Link = "/admin/orders"
                    });
                }
            },
            transactionalSideEffects: true);
    }
    /// <summary>
    /// Mark order as delivered by shipper
    /// </summary>
    public async Task<Result> MarkAsDeliveredAsync(Guid shipperId, Guid orderId)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
        {
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");
        }
        if (order.OrderDetail.Status != OrderStatus.Shipping)
        {
            return HttpErrors.BadRequest("INVALID_STATUS", "Đơn hàng không ở trạng thái đang giao.");
        }
        var shipper = await _shipperRepository.GetShipperByIdAsync(shipperId);
        if (shipper == null || order.OrderDetail.ShipperId != shipper.Id)
        {
            return HttpErrors.Forbidden("FORBIDDEN", "Bạn không được phân công giao đơn hàng này.");
        }

        return await ApplyTransitionAsync(
            order,
            OrderAction.Deliver,
            ActorRole.Shipper,
            shipperId,
            "Shipper đã giao thành công đơn hàng.",
            beforeSave: currentOrder =>
            {
                currentOrder.OrderDetail.ActualDeliveryTime = DateTime.UtcNow;
                shipper.TotalDeliveredOrders++;
            },
            onSuccess: async currentOrder =>
            {
                await CreateRequiredNotificationAsync(currentOrder.CustomerId, new NotificationRequest
                {
                    Title = "Đơn hàng đã được giao",
                    Message = $"Đơn hàng #{currentOrder.OrderCode} của bạn đã được giao thành công!",
                    Type = (int)NotificationType.DELIVERY,
                    Link = "/account?tab=orders"
                });
            },
            transactionalSideEffects: true);
    }

    /// <summary>
    /// Mark order payment as complete (when customer pays)
    /// </summary>
    public async Task<Result> ProcessVnPayPaymentAsync(
        Guid orderId,
        long paidAmount,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        var order = await _orderRepository.GetOrderForPaymentAsync(orderId, cancellationToken);
        if (order == null)
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        if (order.OrderDetail.PaymentMethod != PaymentMethod.VnPay)
            return HttpErrors.BadRequest("INVALID_PAYMENT_METHOD", "Đơn hàng không sử dụng VNPay.");

        var expectedAmount = decimal.Truncate(order.TotalAmount * 100m);
        if (order.TotalAmount <= 0 || expectedAmount != paidAmount)
            return HttpErrors.BadRequest("INVALID_PAYMENT_AMOUNT", "Số tiền thanh toán không khớp với đơn hàng.");

        if (order.OrderDetail.PaymentStatus is PaymentStatus.Paid or PaymentStatus.Refunded)
        {
            await transaction.CommitAsync();
            return Result.Success();
        }

        if (order.OrderDetail.PaymentStatus != PaymentStatus.Unpaid)
            return HttpErrors.Conflict("INVALID_PAYMENT_STATUS", "Trạng thái thanh toán không hợp lệ.");

        var wasCancelled = order.OrderDetail.Status == OrderStatus.Cancelled;
        order.OrderDetail.PaymentStatus = wasCancelled ? PaymentStatus.Refunded : PaymentStatus.Paid;
        if (wasCancelled)
        {
            await _walletService.CreditAsync(
                order.CustomerId,
                order.TotalAmount,
                WalletTransactionType.OrderRefund,
                order.Id,
                $"Hoàn tiền VNPay cho đơn {order.OrderCode} đã bị hủy trước khi thanh toán hoàn tất.",
                cancellationToken);
        }

        try
        {
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            await transaction.RollbackAsync(cancellationToken);
            var (paymentStatus, _) = await _orderRepository.GetPaymentStatusAsync(orderId, cancellationToken);
            if (paymentStatus is PaymentStatus.Paid or PaymentStatus.Refunded)
                return Result.Success();
            return HttpErrors.Conflict("ORDER_CHANGED", "Đơn hàng vừa được cập nhật. VNPay sẽ gửi lại thông báo thanh toán.");
        }

        try
        {
            var admins = await _userRepository.GetUsersByRoleAsync("admin");
            foreach (var admin in admins)
            {
                var notificationRequest = new NotificationRequest
                {
                    Title = wasCancelled ? "Đã hoàn tiền vào ví khách hàng" : "Khách hàng đã thanh toán",
                    Message = wasCancelled
                        ? $"Đơn #{order.OrderCode} đã bị hủy. Tiền thanh toán VNPay được hoàn vào ví khách hàng."
                        : $"Khách hàng đã thanh toán đơn #{order.OrderCode}. Tổng tiền: {order.TotalAmount:N0} VND",
                    Type = (int)NotificationType.PAYMENT,
                    Link = "/admin/orders"
                };
                await _notificationService.CreateNotificationAsync(admin.Id, notificationRequest);
            }

            if (!wasCancelled)
            {
                var restaurantRecipients = await _restaurantRepository.GetNotificationRecipientIdsAsync(order.RestaurantId, cancellationToken);
                if (restaurantRecipients is not null)
                {
                    foreach (var recipientId in restaurantRecipients)
                    {
                        await _notificationService.CreateNotificationAsync(recipientId, new NotificationRequest
                        {
                            Title = "Đơn hàng mới cần xử lý",
                            Message = $"Khách hàng đã thanh toán VNPAY cho đơn #{order.OrderCode}. Tổng tiền: {order.TotalAmount:N0} VND",
                            Type = (int)NotificationType.ORDER,
                            Link = "/restaurant/orders"
                        });
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to send VNPay payment notifications for OrderId={OrderId}, OrderCode={OrderCode}",
                order.Id,
                order.OrderCode);
        }

        await _notificationService.CreateNotificationAsync(order.CustomerId, new NotificationRequest
        {
            Title = wasCancelled ? "Tiền đã được hoàn vào ví" : "Thanh toán thành công",
            Message = wasCancelled
                ? $"Đơn #{order.OrderCode} đã bị hủy. Tiền thanh toán đã được hoàn vào ví FoodDelivery."
                : $"Thanh toán cho đơn #{order.OrderCode} đã được xác nhận.",
            Type = (int)NotificationType.PAYMENT,
            Link = "/account?tab=orders"
        });

        return Result.Success();
    }

    public async Task<Result<RetryVnPayPaymentResponseDto>> RetryVnPayPaymentAsync(
        Guid customerId,
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order?.OrderDetail is null)
            return HttpErrors.NotFound<RetryVnPayPaymentResponseDto>("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");

        if (order.CustomerId != customerId)
            return HttpErrors.Forbidden<RetryVnPayPaymentResponseDto>("FORBIDDEN", "Bạn không có quyền thanh toán đơn hàng này.");

        if (order.OrderDetail.PaymentMethod != PaymentMethod.VnPay)
            return HttpErrors.BadRequest<RetryVnPayPaymentResponseDto>("INVALID_PAYMENT_METHOD", "Đơn hàng này không sử dụng phương thức thanh toán VNPAY.");

        if (order.OrderDetail.PaymentStatus == PaymentStatus.Paid)
            return HttpErrors.BadRequest<RetryVnPayPaymentResponseDto>("ALREADY_PAID", "Đơn hàng này đã được thanh toán thành công.");

        if (order.OrderDetail.Status != OrderStatus.Pending || order.OrderDetail.PaymentStatus != PaymentStatus.Unpaid)
            return HttpErrors.BadRequest<RetryVnPayPaymentResponseDto>("ORDER_NOT_PAYABLE", "Đơn hàng không còn ở trạng thái chờ thanh toán.");

        var nowUtc = DateTime.UtcNow;
        var expiresAt = DateTime.SpecifyKind(order.CreatedAt, DateTimeKind.Utc).AddMinutes(_vnPayPaymentTimeoutMinutes);

        if (nowUtc >= expiresAt)
        {
            var expiredReason = $"Đơn hàng tự động hủy do quá hạn thanh toán VNPAY ({_vnPayPaymentTimeoutMinutes} phút).";
            await CancelUnpaidVnPayOrderAsync(order, expiredReason, nowUtc, cancellationToken);
            return HttpErrors.BadRequest<RetryVnPayPaymentResponseDto>(
                "PAYMENT_EXPIRED",
                $"Đơn hàng #{order.OrderCode} đã quá hạn thanh toán ({_vnPayPaymentTimeoutMinutes} phút) và đã được tự động hủy.");
        }

        // Pre-flight check BEFORE redirecting to VNPay:
        // Prevents charging customers at minute 14 if the restaurant closed or ran out of items in the meantime.
        var restaurant = await _restaurantRepository.GetByIdAsync(order.RestaurantId);
        if (restaurant is null || !restaurant.IsOpen)
        {
            var closeMessage = restaurant?.ClosingMessage ?? "Nhà hàng vừa tạm ngưng nhận đơn trước khi bạn hoàn tất thanh toán.";
            var cancelReason = $"Đơn hàng đã hủy trước khi thanh toán: {closeMessage}";
            await CancelUnpaidVnPayOrderAsync(order, cancelReason, nowUtc, cancellationToken);
            return HttpErrors.Conflict<RetryVnPayPaymentResponseDto>(
                "RESTAURANT_CLOSED_BEFORE_PAYMENT",
                $"Rất tiếc, nhà hàng vừa đóng cửa trước khi bạn thanh toán ({closeMessage}). Đơn #{order.OrderCode} đã được hủy và bạn chưa bị trừ tiền.");
        }

        var activeItems = order.OrderItems.Where(item => !item.IsRemoved).ToList();
        var unavailableNames = new List<string>();
        foreach (var item in activeItems)
        {
            var liveProduct = await _productRepository.GetByIdAsync(item.ProductId);
            if (liveProduct is null || !liveProduct.IsAvailable)
            {
                unavailableNames.Add(item.ProductName);
            }
        }

        if (unavailableNames.Count > 0)
        {
            var joinedNames = string.Join(", ", unavailableNames.Distinct());
            var cancelReason = $"Đơn hàng đã hủy trước khi thanh toán vì món đã hết hàng ({joinedNames}).";
            await CancelUnpaidVnPayOrderAsync(order, cancelReason, nowUtc, cancellationToken);
            return HttpErrors.Conflict<RetryVnPayPaymentResponseDto>(
                "ITEMS_UNAVAILABLE_BEFORE_PAYMENT",
                $"Rất tiếc, món '{joinedNames}' vừa hết hàng trước khi bạn thanh toán. Đơn #{order.OrderCode} đã được hủy để bạn không bị trừ tiền oan.");
        }

        var httpContext = _httpContextAccessor.HttpContext;
        if (httpContext is null)
            return HttpErrors.BadRequest<RetryVnPayPaymentResponseDto>("HTTP_CONTEXT_UNAVAILABLE", "Không thể khởi tạo phiên thanh toán VNPAY.");

        var gateway = _paymentGatewayResolver.GetGateway(PaymentMethod.VnPay);
        var paymentUrl = await gateway.CreatePaymentUrlAsync(order, httpContext);
        if (string.IsNullOrWhiteSpace(paymentUrl))
            return HttpErrors.BadRequest<RetryVnPayPaymentResponseDto>("PAYMENT_URL_FAILED", "Không thể tạo lại đường dẫn thanh toán VNPAY.");

        return Result<RetryVnPayPaymentResponseDto>.Success(new RetryVnPayPaymentResponseDto
        {
            OrderId = order.Id,
            OrderCode = order.OrderCode,
            PaymentUrl = paymentUrl,
            PaymentExpiresAt = expiresAt
        });
    }

    private async Task CancelUnpaidVnPayOrderAsync(
        Order order,
        string cancelReason,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            order.OrderDetail.Status = OrderStatus.Cancelled;
            order.OrderDetail.CancelReason = cancelReason;
            order.UpdatedAt = nowUtc;

            await _orderRepository.AddOrderHistoryAsync(new OrderStatusHistory
            {
                OrderId = order.Id,
                Status = OrderStatus.Cancelled,
                ActionBy = OrderActionBy.System,
                ChangeByUserId = order.CustomerId,
                ChangedAt = nowUtc,
                Note = cancelReason
            });

            if (_voucherService is not null)
                await _voucherService.ReleaseForOrderAsync(order.Id, cancellationToken);

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }

        if (_orderChatService is not null)
            await _orderChatService.NotifyOrderStateChangedAsync(order.Id, OrderStatus.Cancelled, cancellationToken);

        try
        {
            await _notificationService.CreateNotificationAsync(order.CustomerId, new NotificationRequest
            {
                Title = "Đơn hàng chưa thanh toán đã được hủy",
                Message = $"Đơn #{order.OrderCode}: {cancelReason}",
                Type = (int)NotificationType.ORDER,
                Link = "/account?tab=orders"
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Failed to notify customer on unpaid VNPay cancellation for OrderId={OrderId}, OrderCode={OrderCode}",
                order.Id,
                order.OrderCode);
        }
    }

    public async Task<Result> AssignShipperAsync(Guid adminId, Guid orderId, Guid shipperId)
    {
        var order = await _orderRepository.GetOrderById(orderId);
        if (order == null)
        {
            return HttpErrors.NotFound("ORDER_NOT_FOUND", "Không tìm thấy đơn hàng.");
        }

        if (order.OrderDetail.Status != OrderStatus.Confirmed
            && order.OrderDetail.Status != OrderStatus.Preparing
            && order.OrderDetail.Status != OrderStatus.ReadyForPickup)
        {
            return HttpErrors.BadRequest("INVALID_STATUS", "Chỉ có thể phân công shipper cho đơn đã được xác nhận.");
        }

        // Verify shipper exists and has appropriate role
        var shipperUser = await _userRepository.GetUserByIdWithRoleAsync(shipperId);
        var hasShipperRole = shipperUser?.UserRoles.Any(r => r.Role.Name == "Shipper") ?? false;
        if (!hasShipperRole)
        {
            return HttpErrors.BadRequest("INVALID_SHIPPER", "Người dùng này không phải là Shipper.");
        }

        // Get Shipper entity by UserId to get the correct Shipper.Id for FK
        var shipper = await _shipperRepository.GetShipperByIdAsync(shipperId);
        if (shipper == null)
        {
            return HttpErrors.NotFound("SHIPPER_NOT_FOUND", "Không tìm thấy hồ sơ shipper.");
        }
        if (order.CustomerId == shipper.UserId)
        {
            return HttpErrors.BadRequest(
                "SHIPPER_CANNOT_ACCEPT_OWN_ORDER",
                "Không thể phân công đơn hàng cho shipper đã đặt đơn này.");
        }
        if (shipper.Status != ShipperStatus.Approved || !shipper.IsActive || !shipper.IsAvailable)
            return HttpErrors.BadRequest("SHIPPER_NOT_AVAILABLE", "Shipper chưa được duyệt, đang tắt hoặc không nhận đơn.");
        if (!await _userRepository.IsActiveAsync(shipperId))
            return HttpErrors.BadRequest("SHIPPER_NOT_AVAILABLE", "Tài khoản shipper không hoạt động.");

        var assignedAt = DateTime.UtcNow;
        await using var transaction = await _unitOfWork.BeginTransactionAsync();
        var assigned = await _shipperRepository.TryAssignAvailableOrderAsync(orderId, shipper.Id, assignedAt);
        if (assigned == 0)
            return HttpErrors.BadRequest(
                "SHIPPER_BUSY_OR_ORDER_UNAVAILABLE",
                "Shipper đang có đơn cần xử lý hoặc đơn này không còn khả dụng.");

        order.OrderDetail.ShipperId = shipper.Id;
        order.OrderDetail.DispatchStatus = DispatchStatus.Assigned;
        order.OrderDetail.ShipperAssignedAt = assignedAt;
        await _orderRepository.AddOrderHistoryAsync(new OrderStatusHistory
        {
            OrderId = orderId,
            Status = order.OrderDetail.Status,
            ChangeByUserId = adminId,
            ChangedAt = assignedAt,
            ActionBy = OrderActionBy.Admin,
            Note = "Admin đã phân công shipper cho đơn hàng."
        });
        await _unitOfWork.SaveChangesAsync();
        await CreateRequiredNotificationAsync(shipperId, new NotificationRequest
        {
            Title = "Đơn hàng được phân công",
            Message = $"Bạn được phân công giao đơn #{order.OrderCode}. Tổng tiền: {order.TotalAmount:N0} VND",
            Type = (int)NotificationType.DELIVERY,
            Link = "/shipper/assigned"
        });
        await CreateRequiredNotificationAsync(order.CustomerId, new NotificationRequest
        {
            Title = "Shipper đã nhận đơn",
            Message = $"Đơn #{order.OrderCode} đã có shipper nhận giao.",
            Type = (int)NotificationType.DELIVERY,
            Link = "/account?tab=orders"
        });
        await NotifyRestaurantUsersAsync(order.RestaurantId, new NotificationRequest
        {
            Title = "Shipper đã nhận đơn",
            Message = $"Shipper đã nhận giao đơn #{order.OrderCode}.",
            Type = (int)NotificationType.DELIVERY,
            Link = "/restaurant/orders"
        });
        await transaction.CommitAsync();

        if (_orderChatService is not null)
            await _orderChatService.NotifyOrderStateChangedAsync(order.Id, order.OrderDetail.Status);

        return Result.Success();
    }
}