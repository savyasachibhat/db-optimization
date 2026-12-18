namespace OrderDb.Api.Models.Entities;

// A separate table instead of flat fields on Customer/Order - a customer can have more than one
// address, and an order should keep its own shipping address even if the customer later edits
// or deletes that address from their account.
public class Address
{
    public int Id { get; set; }

    public int CustomerId { get; set; }
    public Customer Customer { get; set; } = null!;

    public AddressType Type { get; set; }
    public required string Line1 { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string PostalCode { get; set; }
    public required string Country { get; set; }
}
