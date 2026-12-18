using OrderDb.Api.Models.Entities;

namespace OrderDb.Api.Models.Dtos;

public record OrderItemResponse(int ProductId, string ProductName, decimal UnitPrice, int Quantity);

public record OrderResponse(
    int Id,
    int CustomerId,
    DateTime OrderDate,
    string Status,
    decimal TotalAmount,
    IReadOnlyList<OrderItemResponse> Items);

public record PlaceOrderItemRequest(int ProductId, int Quantity);

public record PlaceOrderRequest(
    int CustomerId,
    int ShippingAddressId,
    PaymentMethod PaymentMethod,
    List<PlaceOrderItemRequest> Items);
