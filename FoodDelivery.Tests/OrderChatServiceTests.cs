using FoodDelivery.DTOs.Chat;
using FoodDelivery.Entities;
using FoodDelivery.Service.Implements;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace FoodDelivery.Tests;

public class OrderChatServiceTests
{
    [Fact]
    public async Task CustomerAndRestaurantCanExchangeMessagesDuringWaitingCustomerDecision()
    {
        await using var harness = await CreateHarnessAsync(OrderStatus.WaitingCustomerDecision, withShipper: false);

        var customerSend = await harness.Service.SendMessageAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant,
            new SendOrderChatMessageDto { Content = "Quán ơi đổi món hết sang trà đào được không?" });

        Assert.True(customerSend.IsSuccess);
        Assert.NotNull(customerSend.Data);
        Assert.Equal(OrderActionBy.Customer, customerSend.Data!.SenderRole);

        var ownerReply = await harness.Service.SendMessageAsync(
            harness.Owner.Id,
            new List<string> { "RestaurantOwner" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant,
            new SendOrderChatMessageDto { Content = "Dạ được ạ, quán đổi ngay cho mình nhé!" });

        Assert.True(ownerReply.IsSuccess);
        Assert.NotNull(ownerReply.Data);
        Assert.Equal(OrderActionBy.RestaurantOwner, ownerReply.Data!.SenderRole);
        Assert.Equal(harness.Restaurant.Name, ownerReply.Data.SenderDisplayName);

        var room = await harness.Service.GetChatRoomAsync(
            harness.StaffUser.Id,
            new List<string> { "RestaurantStaff" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant);

        Assert.True(room.IsSuccess);
        Assert.False(room.Data!.IsLocked);
        Assert.True(room.Data.CanSend);
        Assert.Equal(2, room.Data.Messages.Count);
        Assert.Equal("Quán ơi đổi món hết sang trà đào được không?", room.Data.Messages[0].Content);
        Assert.Equal("Dạ được ạ, quán đổi ngay cho mình nhé!", room.Data.Messages[1].Content);

        harness.VerifyGroupSent(
            NotificationHub.GetOrderChatGroup(harness.Order.Id, OrderChatChannel.CustomerRestaurant),
            OrderChatService.ReceiveOrderChatMessageEvent,
            Times.Exactly(2));
        harness.VerifyGroupSent(
            NotificationHub.GetUserGroup(harness.Owner.Id),
            OrderChatService.OrderChatIncomingAlertEventName,
            Times.Once());
        harness.VerifyGroupSent(
            NotificationHub.GetUserGroup(harness.StaffUser.Id),
            OrderChatService.OrderChatIncomingAlertEventName,
            Times.Once());
        harness.VerifyGroupSent(
            NotificationHub.GetUserGroup(harness.Customer.Id),
            OrderChatService.OrderChatIncomingAlertEventName,
            Times.Once());
    }

    [Fact]
    public async Task CustomerAndAssignedShipperCanExchangeMessagesWhileShipping()
    {
        await using var harness = await CreateHarnessAsync(OrderStatus.Shipping, withShipper: true);

        var shipperSend = await harness.Service.SendMessageAsync(
            harness.ShipperUser!.Id,
            new List<string> { "Shipper" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper,
            new SendOrderChatMessageDto { Content = "Mình sắp tới cổng A rồi nhé." });

        Assert.True(shipperSend.IsSuccess);
        Assert.Equal(OrderActionBy.Shipper, shipperSend.Data!.SenderRole);

        var customerReply = await harness.Service.SendMessageAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper,
            new SendOrderChatMessageDto { Content = "Mình đang đi xuống sảnh nhận ạ." });

        Assert.True(customerReply.IsSuccess);

        var room = await harness.Service.GetChatRoomAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper);

        Assert.True(room.IsSuccess);
        Assert.True(room.Data!.IsCounterpartAssigned);
        Assert.True(room.Data.CanSend);
        Assert.Equal(2, room.Data.Messages.Count);

        harness.VerifyGroupSent(
            NotificationHub.GetOrderChatGroup(harness.Order.Id, OrderChatChannel.CustomerShipper),
            OrderChatService.ReceiveOrderChatMessageEvent,
            Times.Exactly(2));

        // Second consecutive message from customer updates existing unread notification instead of spamming duplicates
        var secondCustomerMsg = await harness.Service.SendMessageAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper,
            new SendOrderChatMessageDto { Content = "Mình mặc áo xanh nhé." });
        Assert.True(secondCustomerMsg.IsSuccess);

        var shipperNotifications = await harness.Context.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == harness.ShipperUser!.Id && n.RelatedOrderId == harness.Order.Id)
            .ToListAsync();
        Assert.Single(shipperNotifications);
        Assert.Contains("/shipper/assigned?", shipperNotifications[0].Link);
        Assert.Contains($"chatOrderId={harness.Order.Id}", shipperNotifications[0].Link);
        Assert.Contains("chatChannel=2", shipperNotifications[0].Link);
        Assert.Contains("chatContext=Shipper", shipperNotifications[0].Link);
        Assert.Contains("Mình mặc áo xanh nhé.", shipperNotifications[0].Message);

        var customerNotifications = await harness.Context.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == harness.Customer.Id && n.RelatedOrderId == harness.Order.Id)
            .ToListAsync();
        Assert.Single(customerNotifications);
        Assert.Contains("/account?tab=orders&", customerNotifications[0].Link);
        Assert.Contains("chatContext=Customer", customerNotifications[0].Link);
    }

    [Fact]
    public async Task CustomerShipperChannelBlocksSendingUntilShipperAssigned()
    {
        await using var harness = await CreateHarnessAsync(OrderStatus.Confirmed, withShipper: false);

        var room = await harness.Service.GetChatRoomAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper);

        Assert.True(room.IsSuccess);
        Assert.False(room.Data!.IsLocked);
        Assert.False(room.Data.IsCounterpartAssigned);
        Assert.False(room.Data.CanSend);

        var send = await harness.Service.SendMessageAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper,
            new SendOrderChatMessageDto { Content = "Alo tài xế ơi?" });

        Assert.False(send.IsSuccess);
        Assert.Equal("SHIPPER_NOT_ASSIGNED", send.ErrorCode);
    }

    [Fact]
    public async Task ChannelIsolationPreventsCrossPartyAndOutsiderAccess()
    {
        await using var harness = await CreateHarnessAsync(OrderStatus.Shipping, withShipper: true);

        // Shipper cannot access Customer <-> Restaurant room
        var shipperInRestaurantChat = await harness.Service.GetChatRoomAsync(
            harness.ShipperUser!.Id,
            new List<string> { "Shipper" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant);
        Assert.False(shipperInRestaurantChat.IsSuccess);
        Assert.Equal("CHAT_FORBIDDEN", shipperInRestaurantChat.ErrorCode);

        // Restaurant owner cannot access Customer <-> Shipper room
        var ownerInShipperChat = await harness.Service.GetChatRoomAsync(
            harness.Owner.Id,
            new List<string> { "RestaurantOwner" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper);
        Assert.False(ownerInShipperChat.IsSuccess);
        Assert.Equal("CHAT_FORBIDDEN", ownerInShipperChat.ErrorCode);

        // Outsider cannot access any room
        var outsiderResult = await harness.Service.SendMessageAsync(
            harness.Outsider.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant,
            new SendOrderChatMessageDto { Content = "Hack" });
        Assert.False(outsiderResult.IsSuccess);
        Assert.Equal("CHAT_FORBIDDEN", outsiderResult.ErrorCode);
    }

    [Theory]
    [InlineData(OrderStatus.Completed)]
    [InlineData(OrderStatus.Cancelled)]
    public async Task ChatAutomaticallyLocksWhenOrderCompletedOrCancelled(OrderStatus terminalStatus)
    {
        await using var harness = await CreateHarnessAsync(OrderStatus.Shipping, withShipper: true);

        // Send a message while active
        var initialSend = await harness.Service.SendMessageAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper,
            new SendOrderChatMessageDto { Content = "Cảm ơn bạn nhé!" });
        Assert.True(initialSend.IsSuccess);

        // Transition order to Completed or Cancelled
        var detail = await harness.Context.OrderDetails.SingleAsync(od => od.OrderId == harness.Order.Id);
        detail.Status = terminalStatus;
        await harness.Context.SaveChangesAsync();

        await harness.Service.NotifyOrderStateChangedAsync(harness.Order.Id, terminalStatus);

        // History remains readable, but room is locked
        var room = await harness.Service.GetChatRoomAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper);
        Assert.True(room.IsSuccess);
        Assert.True(room.Data!.IsLocked);
        Assert.False(room.Data.CanSend);
        Assert.False(string.IsNullOrWhiteSpace(room.Data.LockReason));
        Assert.Single(room.Data.Messages);

        // Sending is now rejected
        var blockedSend = await harness.Service.SendMessageAsync(
            harness.ShipperUser!.Id,
            new List<string> { "Shipper" },
            harness.Order.Id,
            OrderChatChannel.CustomerShipper,
            new SendOrderChatMessageDto { Content = "Tin nhắn sau khi khóa" });
        Assert.False(blockedSend.IsSuccess);
        Assert.Equal("CHAT_LOCKED", blockedSend.ErrorCode);

        harness.VerifyGroupSent(
            NotificationHub.GetOrderChatGroup(harness.Order.Id, OrderChatChannel.CustomerRestaurant),
            OrderChatService.OrderChatStateChangedEventName,
            Times.Once());
        harness.VerifyGroupSent(
            NotificationHub.GetOrderChatGroup(harness.Order.Id, OrderChatChannel.CustomerShipper),
            OrderChatService.OrderChatStateChangedEventName,
            Times.Once());
    }

    [Fact]
    public async Task AdminCanReadHistoryButCannotSendMessages()
    {
        await using var harness = await CreateHarnessAsync(OrderStatus.Preparing, withShipper: true);

        var room = await harness.Service.GetChatRoomAsync(
            harness.AdminUser.Id,
            new List<string> { "Admin" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant);
        Assert.True(room.IsSuccess);
        Assert.False(room.Data!.CanSend);

        var send = await harness.Service.SendMessageAsync(
            harness.AdminUser.Id,
            new List<string> { "Admin" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant,
            new SendOrderChatMessageDto { Content = "Admin test" });
        Assert.False(send.IsSuccess);
        Assert.Equal("CHAT_READ_ONLY", send.ErrorCode);
    }

    [Fact]
    public async Task SendMessageValidatesContentAndGetAvailableChannelsReflectsRole()
    {
        await using var harness = await CreateHarnessAsync(OrderStatus.Shipping, withShipper: true);

        var emptyResult = await harness.Service.SendMessageAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant,
            new SendOrderChatMessageDto { Content = "   " });
        Assert.False(emptyResult.IsSuccess);
        Assert.Equal("INVALID_MESSAGE", emptyResult.ErrorCode);

        var tooLongResult = await harness.Service.SendMessageAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id,
            OrderChatChannel.CustomerRestaurant,
            new SendOrderChatMessageDto { Content = new string('a', 1001) });
        Assert.False(tooLongResult.IsSuccess);
        Assert.Equal("INVALID_MESSAGE", tooLongResult.ErrorCode);

        var customerChannels = await harness.Service.GetAvailableChannelsAsync(
            harness.Customer.Id,
            new List<string> { "Customer" },
            harness.Order.Id);
        Assert.True(customerChannels.IsSuccess);
        Assert.Equal(2, customerChannels.Data!.Count);

        var ownerChannels = await harness.Service.GetAvailableChannelsAsync(
            harness.Owner.Id,
            new List<string> { "RestaurantOwner" },
            harness.Order.Id);
        Assert.True(ownerChannels.IsSuccess);
        Assert.Single(ownerChannels.Data!);
        Assert.Equal(OrderChatChannel.CustomerRestaurant, ownerChannels.Data![0].Channel);

        var shipperChannels = await harness.Service.GetAvailableChannelsAsync(
            harness.ShipperUser!.Id,
            new List<string> { "Shipper" },
            harness.Order.Id);
        Assert.True(shipperChannels.IsSuccess);
        Assert.Single(shipperChannels.Data!);
        Assert.Equal(OrderChatChannel.CustomerShipper, shipperChannels.Data![0].Channel);
    }

    private static async Task<ChatTestHarness> CreateHarnessAsync(OrderStatus status, bool withShipper)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var context = new FoodContext(new DbContextOptionsBuilder<FoodContext>()
            .UseSqlite(connection)
            .Options);
        await context.Database.EnsureCreatedAsync();

        var customer = CreateUser("Khách Hàng Test", "customer@test.local");
        var owner = CreateUser("Chủ Quán Test", "owner@test.local");
        var staffUser = CreateUser("Nhân Viên Test", "staff@test.local");
        var outsider = CreateUser("Người Lạ", "outsider@test.local");
        var adminUser = CreateUser("Quản Trị Viên", "admin@test.local");
        var shipperUser = withShipper ? CreateUser("Tài Xế Test", "shipper@test.local") : null;

        var restaurant = new Restaurant
        {
            Id = Guid.NewGuid(),
            OwnerId = owner.Id,
            Owner = owner,
            Name = "Quán Bún Bò Huế",
            Address = "123 Lê Duẩn",
            Phone = "0905111222",
            ApplicationStatus = RestaurantApplicationStatus.Approved,
            IsOpen = true,
            OpenTime = new TimeSpan(7, 0, 0),
            CloseTime = new TimeSpan(22, 0, 0),
            Latitude = 16.06,
            Longitude = 108.21
        };

        var staff = new Staff
        {
            Id = Guid.NewGuid(),
            UserId = staffUser.Id,
            User = staffUser,
            RestaurantId = restaurant.Id,
            Restaurant = restaurant,
            Position = "Cashier",
            IsActive = true
        };

        Shipper? shipper = null;
        if (shipperUser is not null)
        {
            shipper = new Shipper
            {
                Id = Guid.NewGuid(),
                UserId = shipperUser.Id,
                User = shipperUser,
                IdentityCard = "012345678901",
                VehicleType = "Xe máy",
                VehiclePlate = "43A1-99999",
                Status = ShipperStatus.Approved,
                IsActive = true,
                IsAvailable = true
            };
        }

        var orderId = Guid.NewGuid();
        var order = new Order
        {
            Id = orderId,
            CustomerId = customer.Id,
            Customer = customer,
            RestaurantId = restaurant.Id,
            Restaurant = restaurant,
            OrderCode = $"FD-CHAT-{orderId.ToString()[..6].ToUpperInvariant()}",
            ShippingAddress = "45 Nguyễn Văn Linh",
            ReceiverName = customer.FullName,
            ReceiverPhone = "0905000111",
            Subtotal = 85_000m,
            ShippingFee = 15_000m,
            TotalAmount = 100_000m,
            CreatedAt = DateTime.UtcNow,
            OrderDetail = new OrderDetail
            {
                Id = Guid.NewGuid(),
                OrderId = orderId,
                Status = status,
                DispatchStatus = shipper is not null ? DispatchStatus.Assigned : DispatchStatus.Searching,
                ShipperId = shipper?.Id,
                Shipper = shipper,
                ShipperAssignedAt = shipper is not null ? DateTime.UtcNow : null,
                PaymentMethod = PaymentMethod.Cash,
                PaymentStatus = PaymentStatus.Unpaid
            }
        };

        context.Users.AddRange(customer, owner, staffUser, outsider, adminUser);
        if (shipperUser is not null)
            context.Users.Add(shipperUser);
        context.Restaurants.Add(restaurant);
        context.Staff.Add(staff);
        if (shipper is not null)
            context.Shippers.Add(shipper);
        context.Orders.Add(order);
        await context.SaveChangesAsync();

        var groupProxies = new Dictionary<string, Mock<IClientProxy>>();
        var clients = new Mock<IHubClients>();
        clients.Setup(c => c.Group(It.IsAny<string>()))
            .Returns((string groupName) =>
            {
                if (!groupProxies.TryGetValue(groupName, out var proxy))
                {
                    proxy = new Mock<IClientProxy>();
                    proxy.Setup(p => p.SendCoreAsync(
                            It.IsAny<string>(),
                            It.IsAny<object?[]>(),
                            It.IsAny<CancellationToken>()))
                        .Returns(Task.CompletedTask);
                    groupProxies[groupName] = proxy;
                }
                return proxy.Object;
            });

        var hubContext = new Mock<IHubContext<NotificationHub>>();
        hubContext.SetupGet(h => h.Clients).Returns(clients.Object);

        var service = new OrderChatService(
            context,
            hubContext.Object,
            NullLogger<OrderChatService>.Instance);

        return new ChatTestHarness(
            connection,
            context,
            service,
            customer,
            owner,
            staffUser,
            outsider,
            adminUser,
            shipperUser,
            restaurant,
            order,
            groupProxies);
    }

    private static User CreateUser(string fullName, string email) => new()
    {
        Id = Guid.NewGuid(),
        FullName = fullName,
        Email = email,
        Phone = "0905123456",
        IsActive = true,
        CreatedAt = DateTime.UtcNow
    };

    private sealed class ChatTestHarness : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly Dictionary<string, Mock<IClientProxy>> _groupProxies;

        public ChatTestHarness(
            SqliteConnection connection,
            FoodContext context,
            OrderChatService service,
            User customer,
            User owner,
            User staffUser,
            User outsider,
            User adminUser,
            User? shipperUser,
            Restaurant restaurant,
            Order order,
            Dictionary<string, Mock<IClientProxy>> groupProxies)
        {
            _connection = connection;
            Context = context;
            Service = service;
            Customer = customer;
            Owner = owner;
            StaffUser = staffUser;
            Outsider = outsider;
            AdminUser = adminUser;
            ShipperUser = shipperUser;
            Restaurant = restaurant;
            Order = order;
            _groupProxies = groupProxies;
        }

        public FoodContext Context { get; }
        public OrderChatService Service { get; }
        public User Customer { get; }
        public User Owner { get; }
        public User StaffUser { get; }
        public User Outsider { get; }
        public User AdminUser { get; }
        public User? ShipperUser { get; }
        public Restaurant Restaurant { get; }
        public Order Order { get; }

        public void VerifyGroupSent(string groupName, string methodName, Times times)
        {
            Assert.True(_groupProxies.TryGetValue(groupName, out var proxy), $"Expected SignalR group '{groupName}' to be invoked.");
            proxy!.Verify(
                p => p.SendCoreAsync(
                    methodName,
                    It.IsAny<object?[]>(),
                    It.IsAny<CancellationToken>()),
                times);
        }

        public async ValueTask DisposeAsync()
        {
            await Context.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
