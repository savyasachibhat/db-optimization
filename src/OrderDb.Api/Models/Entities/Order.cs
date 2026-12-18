namespace OrderDb.Api.Models.Entities;

public class Order
{
    public int Id { get; set; }

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public int ShippingAddressId { get; set; }
    public Address ShippingAddress { get; set; } = null!;

    public DateTime OrderDate { get; set; } = DateTime.UtcNow;
    public OrderStatus Status { get; set; } = OrderStatus.Pending;

    // Stored instead of always summing OrderItems - a deliberate denormalization. Recomputing the
    // total from every order's items on every list query is wasted work once an order is placed
    // and its items stop changing; this is the kind of tradeoff worth calling out, not hiding.
    public decimal TotalAmount { get; set; }

    public ICollection<OrderItem> Items { get; set; } = [];
    public Payment? Payment { get; set; }
}
