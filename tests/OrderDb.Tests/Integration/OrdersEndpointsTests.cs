using System.Net;
using System.Net.Http.Json;
using OrderDb.Api.Models.Dtos;
using Xunit;

namespace OrderDb.Tests.Integration;

public class OrdersEndpointsTests : IAsyncLifetime
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        _factory = new CustomWebApplicationFactory();
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private async Task<(int CustomerId, int AddressId)> GetDemoCustomerAsync()
    {
        var customer = await _client.GetFromJsonAsync<CustomerResponse>("/api/customers/1");
        return (customer!.Id, customer.Addresses[0].Id);
    }

    private async Task<ProductResponse> GetProductWithStockAsync(int minimumStock)
    {
        var products = await _client.GetFromJsonAsync<List<ProductResponse>>("/api/products");
        return products!.First(p => p.StockQuantity >= minimumStock);
    }

    [Fact]
    public async Task PlaceOrder_WithEnoughStock_CreatesOrderAndDecrementsStock()
    {
        var (customerId, addressId) = await GetDemoCustomerAsync();
        var product = await GetProductWithStockAsync(2);

        var response = await _client.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            customerId, addressId, OrderDb.Api.Models.Entities.PaymentMethod.Upi,
            [new PlaceOrderItemRequest(product.Id, 2)]));

        var order = await response.Content.ReadFromJsonAsync<OrderResponse>();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Single(order!.Items);
        Assert.Equal(2, order.Items[0].Quantity);

        var updatedProduct = await _client.GetFromJsonAsync<ProductResponse>($"/api/products/{product.Id}");
        Assert.Equal(product.StockQuantity - 2, updatedProduct!.StockQuantity);
    }

    [Fact]
    public async Task PlaceOrder_NotEnoughStock_RollsBackAndLeavesStockUnchanged()
    {
        var (customerId, addressId) = await GetDemoCustomerAsync();
        var product = await GetProductWithStockAsync(1);
        var tooMany = product.StockQuantity + 1000;

        var response = await _client.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            customerId, addressId, OrderDb.Api.Models.Entities.PaymentMethod.Upi,
            [new PlaceOrderItemRequest(product.Id, tooMany)]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        // Stock must be exactly what it was before the failed attempt - nothing partially applied.
        var unchangedProduct = await _client.GetFromJsonAsync<ProductResponse>($"/api/products/{product.Id}");
        Assert.Equal(product.StockQuantity, unchangedProduct!.StockQuantity);
    }

    [Fact]
    public async Task PlaceOrder_SecondItemHasInsufficientStock_RollsBackFirstItemToo()
    {
        // Proves the rollback is atomic across the whole order, not just the item that failed:
        // the first item has plenty of stock and would succeed on its own, but the order as a
        // whole must still fail and leave the first product's stock untouched.
        var (customerId, addressId) = await GetDemoCustomerAsync();
        var products = await _client.GetFromJsonAsync<List<ProductResponse>>("/api/products");
        var goodProduct = products!.First(p => p.StockQuantity >= 1);
        var badProduct = products!.First(p => p.Id != goodProduct.Id);
        var tooMany = badProduct.StockQuantity + 1000;

        var response = await _client.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            customerId, addressId, OrderDb.Api.Models.Entities.PaymentMethod.Upi,
            [new PlaceOrderItemRequest(goodProduct.Id, 1), new PlaceOrderItemRequest(badProduct.Id, tooMany)]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);

        var unchangedGoodProduct = await _client.GetFromJsonAsync<ProductResponse>($"/api/products/{goodProduct.Id}");
        Assert.Equal(goodProduct.StockQuantity, unchangedGoodProduct!.StockQuantity);
    }

    [Fact]
    public async Task PlaceOrder_UnknownProduct_Returns422()
    {
        var (customerId, addressId) = await GetDemoCustomerAsync();

        var response = await _client.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            customerId, addressId, OrderDb.Api.Models.Entities.PaymentMethod.Upi,
            [new PlaceOrderItemRequest(999999, 1)]));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task GetById_UnknownOrder_Returns404()
    {
        var response = await _client.GetAsync("/api/orders/999999");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetAll_NaiveAndOptimizedModes_ReturnSameOrders_ButNaiveIssuesMoreQueries()
    {
        var (customerId, addressId) = await GetDemoCustomerAsync();
        var product = await GetProductWithStockAsync(1);

        // Place a couple of orders so there's more than one row for both modes to list.
        for (var i = 0; i < 3; i++)
        {
            await _client.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
                customerId, addressId, OrderDb.Api.Models.Entities.PaymentMethod.Upi,
                [new PlaceOrderItemRequest(product.Id, 1)]));
        }

        var naive = await _client.GetFromJsonAsync<OrdersListResponse>("/api/orders?mode=naive");
        var optimized = await _client.GetFromJsonAsync<OrdersListResponse>("/api/orders?mode=optimized");

        Assert.Equal(naive!.Orders.Count, optimized!.Orders.Count);
        Assert.True(naive.QueryCount > optimized.QueryCount,
            $"Expected naive mode ({naive.QueryCount} queries) to issue more queries than optimized mode ({optimized.QueryCount} queries).");
    }
}
