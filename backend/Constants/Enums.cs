public enum OrderStatus
{
    Pending = 1,                    // Khách vừa đặt
    WaitingCustomerDecision = 2,    // Nhà hàng báo hết món → chờ khách phản hồi
    Confirmed = 3,                  // Khách đồng ý tiếp tục
    Preparing = 4,                  // Đang nấu
    ReadyForPickup = 5,             // Chờ shipper
    Shipping = 6,                   // Đang giao
    Completed = 7,                  // Hoàn tất
    Cancelled = 8                   // Bị hủy
}
public enum PaymentMethod
{
    Cash = 0,
    Card = 1,
    Momo = 2,
    VnPay = 3,
    Wallet = 4
}
public enum PaymentStatus
{
    Unpaid = 0,
    Paid = 1,
    Refunded = 2
}
public enum OrderActionBy
{
    System = 0,
    Customer = 1,
    Admin = 2,
    Shipper = 3,
    RestaurantOwner = 4,
    RestaurantStaff = 5
}

public enum ShipperStatus
{
    Pending,
    Approved,
    Rejected
}

public enum DispatchStatus
{
    NotStarted,
    Searching,
    Assigned,
    NoDriverFound
}

public enum RestaurantApplicationStatus
{
    Pending,
    Approved,
    Rejected
}

public enum RoleAppealStatus
{
    Pending,
    Approved,
    Rejected
}

public enum VoucherScope
{
    Platform = 0,
    Restaurant = 1
}

public enum VoucherDiscountType
{
    Percentage = 0,
    FixedAmount = 1,
    FreeShip = 2
}

public enum VoucherUsageStatus
{
    Applied = 0,
    Released = 1
}

public enum OrderChatChannel
{
    CustomerRestaurant = 1,
    CustomerShipper = 2
}

public enum ModifierSelectionType
{
    Single = 0,
    Multiple = 1
}
