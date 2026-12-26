namespace FoodDelivery.Entities
{
    public class Order
    {
        public Guid Id {get; set;} = Guid.NewGuid();
        public Guid CustomerId {get; set;} 
        public User Customer { get; set; } = null!;
        public string OrderCode { get; set; } = string.Empty;
        public string ShippingAddress {get; set;} = string.Empty;
        public double? ShippingLatitude { get; set; }
        public double? ShippingLongitude { get; set; }
        public string ReceiverName {get; set;} = string.Empty;
        public string ReceiverPhone {get; set;} = string.Empty;
        public decimal Subtotal { get; set; }
        public decimal FoodDiscountAmount { get; set; }
        public decimal ShippingDiscountAmount { get; set; }
        public decimal TotalAmount {get; set;}
        public decimal ShippingFee {get; set;}
        public decimal PlatformFee { get; set; }
        public Guid? VoucherId { get; set; }
        public string? VoucherCode { get; set; }
        public virtual Voucher? Voucher { get; set; }
        public string? Note {get; set;}
        public DateTime CreatedAt{get; set;} = DateTime.Now;
        public DateTime? UpdatedAt{get; set;}
        public Guid RestaurantId { get; set; }
        public virtual Restaurant Restaurant { get; set; } = null!;
        public virtual OrderDetail OrderDetail {get; set;} = null!; 
        public virtual ICollection<OrderItem> OrderItems {get; set;} = new List<OrderItem>();
        public virtual ICollection<OrderStatusHistory> OrderStatusHistories {get; set;} = new List<OrderStatusHistory>();
        public virtual ICollection<OrderChatMessage> ChatMessages { get; set; } = new List<OrderChatMessage>();
    }
}