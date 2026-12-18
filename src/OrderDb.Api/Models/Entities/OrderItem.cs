namespace OrderDb.Api.Models.Entities;

public class OrderItem
{
    public int Id { get; set; }

    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    // Snapshot of the product's price at the moment of purchase - never reads Product.Price
    // after the fact. Product prices change over time; past orders must not.
    public decimal UnitPrice { get; set; }
    public int Quantity { get; set; }
}
