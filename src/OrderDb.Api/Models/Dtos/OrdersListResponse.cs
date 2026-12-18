namespace OrderDb.Api.Models.Dtos;

public record OrdersListResponse(IReadOnlyList<OrderResponse> Orders, int QueryCount);
