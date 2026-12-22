namespace FoodDelivery.DTOs.Chat;

public sealed class OrderChatMessageDto
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public OrderChatChannel Channel { get; set; }
    public Guid SenderUserId { get; set; }
    public string SenderDisplayName { get; set; } = string.Empty;
    public OrderActionBy SenderRole { get; set; }
    public string Content { get; set; } = string.Empty;
    public bool IsSystemMessage { get; set; }
    public DateTime SentAt { get; set; }
}

public sealed class OrderChatChannelSummaryDto
{
    public OrderChatChannel Channel { get; set; }
    public string Title { get; set; } = string.Empty;
    public string CounterpartName { get; set; } = string.Empty;
    public string? CounterpartPhone { get; set; }
    public bool IsAvailable { get; set; }
    public bool IsLocked { get; set; }
    public bool CanSend { get; set; }
    public string? StatusMessage { get; set; }
    public int MessageCount { get; set; }
    public string? LastMessagePreview { get; set; }
    public DateTime? LastMessageAt { get; set; }
}

public sealed class OrderChatRoomDto
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public OrderChatChannel Channel { get; set; }
    public OrderStatus OrderStatus { get; set; }
    public bool IsLocked { get; set; }
    public string? LockReason { get; set; }
    public bool CanSend { get; set; }
    public string? CannotSendReason { get; set; }
    public string CounterpartName { get; set; } = string.Empty;
    public string? CounterpartPhone { get; set; }
    public string CounterpartRoleLabel { get; set; } = string.Empty;
    public bool IsCounterpartAssigned { get; set; }
    public string? ShipperVehicleInfo { get; set; }
    public List<OrderChatMessageDto> Messages { get; set; } = new();
}

public sealed class SendOrderChatMessageDto
{
    public string Content { get; set; } = string.Empty;
    public string? SenderContext { get; set; }
}

public sealed class OrderChatStateChangedEvent
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public OrderStatus OrderStatus { get; set; }
    public bool IsLocked { get; set; }
    public string? LockReason { get; set; }
    public bool HasShipper { get; set; }
    public string? ShipperName { get; set; }
}

public sealed class OrderChatIncomingAlertEvent
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public OrderChatChannel Channel { get; set; }
    public Guid MessageId { get; set; }
    public string SenderDisplayName { get; set; } = string.Empty;
    public OrderActionBy SenderRole { get; set; }
    public string Preview { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
}
