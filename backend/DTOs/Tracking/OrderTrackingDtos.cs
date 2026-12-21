namespace FoodDelivery.DTOs.Tracking;

public class UpdateShipperLocationDto
{
    public double Latitude { get; set; }
    public double Longitude { get; set; }
}

public class OrderLiveLocationEvent
{
    public Guid OrderId { get; set; }
    public Guid ShipperId { get; set; }
    public string ShipperName { get; set; } = string.Empty;
    public string VehicleType { get; set; } = string.Empty;
    public string VehiclePlate { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class OrderTrackingResponseDto
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public OrderStatus Status { get; set; }
    public DispatchStatus DispatchStatus { get; set; }
    public DateTime? EstimatedDeliveryTime { get; set; }

    public Guid RestaurantId { get; set; }
    public string RestaurantName { get; set; } = string.Empty;
    public string RestaurantAddress { get; set; } = string.Empty;
    public double RestaurantLatitude { get; set; }
    public double RestaurantLongitude { get; set; }

    public string ShippingAddress { get; set; } = string.Empty;
    public double? ShippingLatitude { get; set; }
    public double? ShippingLongitude { get; set; }

    public Guid? ShipperId { get; set; }
    public string? ShipperName { get; set; }
    public string? ShipperPhone { get; set; }
    public string? ShipperVehicleType { get; set; }
    public string? ShipperVehiclePlate { get; set; }
    public double? ShipperLatitude { get; set; }
    public double? ShipperLongitude { get; set; }
    public DateTime? LastLocationUpdatedAt { get; set; }
}

public class ShipperOrderOfferDto
{
    public Guid OrderId { get; set; }
    public string OrderCode { get; set; } = string.Empty;
    public string RestaurantName { get; set; } = string.Empty;
    public string RestaurantAddress { get; set; } = string.Empty;
    public string CustomerName { get; set; } = string.Empty;
    public string ShippingAddress { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal ShippingFee { get; set; }
    public decimal TotalAmount { get; set; }
    public int? PrepMinutes { get; set; }
    public double? DistanceToRestaurantKm { get; set; }
    public DateTime OfferedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int RemainingSeconds { get; set; }
}

public class RejectOfferRequestDto
{
    public string? Reason { get; set; }
}
