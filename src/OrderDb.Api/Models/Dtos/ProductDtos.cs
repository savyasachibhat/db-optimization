namespace OrderDb.Api.Models.Dtos;

public record ProductResponse(int Id, string Sku, string Name, decimal Price, int StockQuantity, string CategoryName);
