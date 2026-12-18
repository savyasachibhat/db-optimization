using OrderDb.Api.Common;
using OrderDb.Api.Data;
using OrderDb.Api.Models.Dtos;
using OrderDb.Api.Models.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace OrderDb.Api.Controllers;

[ApiController]
[Route("api/orders")]
public class OrdersController(AppDbContext db, QueryCounter queryCounter) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<OrdersListResponse>> GetAll(
        [FromQuery] string mode = "optimized", [FromQuery] int? customerId = null, [FromQuery] int take = 20)
    {
        List<OrderResponse> responses;

        if (string.Equals(mode, "naive", StringComparison.OrdinalIgnoreCase))
        {
            // Classic N+1: one query for the list of orders, then one MORE query per order to
            // fetch its items - exactly the pattern a loop over a navigation property produces by
            // accident. For 20 orders that's 21 round trips instead of 1.
            var naiveQuery = db.Orders.AsQueryable();
            if (customerId is not null)
            {
                naiveQuery = naiveQuery.Where(o => o.CustomerId == customerId);
            }

            var orders = await naiveQuery.OrderByDescending(o => o.OrderDate).Take(take).ToListAsync();

            responses = [];
            foreach (var order in orders)
            {
                var items = await db.OrderItems
                    .Include(i => i.Product)
                    .Where(i => i.OrderId == order.Id)
                    .ToListAsync();

                responses.Add(new OrderResponse(
                    order.Id, order.CustomerId, order.OrderDate, order.Status.ToString(), order.TotalAmount,
                    items.Select(i => new OrderItemResponse(i.ProductId, i.Product.Name, i.UnitPrice, i.Quantity)).ToList()));
            }
        }
        else
        {
            // One query total: the items (and their product names) are pulled in via Include
            // instead of being fetched order-by-order.
            var optimizedQuery = db.Orders.Include(o => o.Items).ThenInclude(i => i.Product).AsQueryable();
            if (customerId is not null)
            {
                optimizedQuery = optimizedQuery.Where(o => o.CustomerId == customerId);
            }

            var orders = await optimizedQuery.OrderByDescending(o => o.OrderDate).Take(take).ToListAsync();
            responses = orders.Select(ToResponse).ToList();
        }

        return new OrdersListResponse(responses, queryCounter.Count);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderResponse>> GetById(int id)
    {
        var order = await db.Orders.Include(o => o.Items).ThenInclude(i => i.Product).FirstOrDefaultAsync(o => o.Id == id);
        return order is null ? NotFound() : ToResponse(order);
    }

    // Places an order as one all-or-nothing transaction: every item's stock gets checked and
    // decremented, the order and its items get created, and the payment record gets created -
    // or none of it does. A deliberate stock shortage anywhere in the list rolls the whole thing
    // back, not just the item that failed.
    [HttpPost]
    public async Task<ActionResult<OrderResponse>> PlaceOrder(PlaceOrderRequest request)
    {
        if (request.Items.Count == 0)
        {
            return BadRequest(new { message = "An order must contain at least one item." });
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        try
        {
            var order = new Order
            {
                CustomerId = request.CustomerId,
                ShippingAddressId = request.ShippingAddressId,
            };

            decimal total = 0;
            foreach (var item in request.Items)
            {
                var product = await db.Products.FirstOrDefaultAsync(p => p.Id == item.ProductId)
                    ?? throw new InvalidOperationException($"No product exists with ID {item.ProductId}.");

                if (product.StockQuantity < item.Quantity)
                {
                    throw new InvalidOperationException(
                        $"Not enough stock for '{product.Name}': requested {item.Quantity}, only {product.StockQuantity} available.");
                }

                product.StockQuantity -= item.Quantity;
                total += product.Price * item.Quantity;
                order.Items.Add(new OrderItem { ProductId = product.Id, UnitPrice = product.Price, Quantity = item.Quantity });
            }

            order.TotalAmount = total;
            order.Status = OrderStatus.Paid;
            db.Orders.Add(order);
            await db.SaveChangesAsync();

            db.Payments.Add(new Payment { OrderId = order.Id, Amount = total, Method = request.PaymentMethod });
            await db.SaveChangesAsync();

            await transaction.CommitAsync();

            var created = await db.Orders.Include(o => o.Items).ThenInclude(i => i.Product).FirstAsync(o => o.Id == order.Id);
            return CreatedAtAction(nameof(GetById), new { id = order.Id }, ToResponse(created));
        }
        catch (InvalidOperationException ex)
        {
            await transaction.RollbackAsync();
            return UnprocessableEntity(new { message = ex.Message });
        }
    }

    private static OrderResponse ToResponse(Order order) => new(
        order.Id, order.CustomerId, order.OrderDate, order.Status.ToString(), order.TotalAmount,
        order.Items.Select(i => new OrderItemResponse(i.ProductId, i.Product.Name, i.UnitPrice, i.Quantity)).ToList());
}
