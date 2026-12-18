using OrderDb.Api.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace OrderDb.Api.Data;

public static class DbSeeder
{
    private static readonly string[] FirstNames =
        ["Aarav", "Vivaan", "Aditya", "Vihaan", "Arjun", "Ananya", "Diya", "Ishita", "Kavya", "Myra",
         "Priya", "Rohan", "Kabir", "Advait", "Sai", "Meera", "Riya", "Tanya", "Dev", "Neha"];

    private static readonly string[] LastNames =
        ["Sharma", "Verma", "Gupta", "Reddy", "Iyer", "Nair", "Patel", "Singh", "Rao", "Mehta",
         "Joshi", "Kulkarni", "Desai", "Chopra", "Bose"];

    // A handful of categories/products plus one customer, so the API has something to show
    // immediately without running the (much larger, much slower) benchmark generator below.
    public static async Task SeedCoreDataAsync(AppDbContext db)
    {
        if (await db.Categories.AnyAsync())
        {
            return;
        }

        var categories = new[]
        {
            new Category { Name = "Electronics" },
            new Category { Name = "Groceries" },
            new Category { Name = "Stationery" },
            new Category { Name = "Home & Kitchen" },
            new Category { Name = "Fashion" },
        };
        db.Categories.AddRange(categories);
        await db.SaveChangesAsync();

        var random = new Random(42);
        var products = Enumerable.Range(1, 50).Select(i => new Product
        {
            Sku = $"SKU-{i:D4}",
            Name = $"Product {i}",
            Price = random.Next(50, 5000),
            StockQuantity = random.Next(0, 500),
            CategoryId = categories[random.Next(categories.Length)].Id,
        }).ToList();
        db.Products.AddRange(products);
        await db.SaveChangesAsync();

        var demoCustomer = new Customer { Email = "ananya.sharma@orderdb.local", FirstName = "Ananya", LastName = "Sharma" };
        db.Customers.Add(demoCustomer);
        await db.SaveChangesAsync();

        db.Addresses.Add(new Address
        {
            CustomerId = demoCustomer.Id,
            Type = AddressType.Shipping,
            Line1 = "221B Residency Road",
            City = "Bengaluru",
            State = "Karnataka",
            PostalCode = "560025",
            Country = "India",
        });
        await db.SaveChangesAsync();
    }

    // Generates a large, realistic-shaped dataset purely so the index benchmark has enough rows
    // to show a real difference. This is synthetic backfill, not the normal order-placement flow -
    // it doesn't touch product stock, it just needs orders spread across dates and statuses.
    public static async Task SeedBenchmarkDataAsync(AppDbContext db, int customerCount, int ordersPerCustomer)
    {
        if (await db.Orders.CountAsync() >= customerCount * ordersPerCustomer)
        {
            Console.WriteLine("Benchmark data already present at or above the requested scale - skipping.");
            return;
        }

        var productIds = await db.Products.Select(p => new { p.Id, p.Price }).ToListAsync();
        var random = new Random(123);
        var startDate = DateTime.UtcNow.AddYears(-2);
        var statuses = Enum.GetValues<OrderStatus>();

        for (var c = 0; c < customerCount; c++)
        {
            var first = FirstNames[random.Next(FirstNames.Length)];
            var last = LastNames[random.Next(LastNames.Length)];
            var customer = new Customer
            {
                Email = $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}{c}@orderdb.local",
                FirstName = first,
                LastName = last,
            };
            db.Customers.Add(customer);
            await db.SaveChangesAsync();

            var address = new Address
            {
                CustomerId = customer.Id,
                Type = AddressType.Shipping,
                Line1 = $"{random.Next(1, 999)} MG Road",
                City = "Pune",
                State = "Maharashtra",
                PostalCode = "411001",
                Country = "India",
            };
            db.Addresses.Add(address);
            await db.SaveChangesAsync();

            for (var o = 0; o < ordersPerCustomer; o++)
            {
                var orderDate = startDate.AddDays(random.Next(0, 730));

                // Skew toward Paid/Shipped, with Cancelled and Pending as smaller slices - matches
                // real order distributions and keeps the benchmark query's result set selective.
                var status = random.Next(100) switch
                {
                    < 10 => OrderStatus.Cancelled,
                    < 20 => OrderStatus.Pending,
                    < 60 => OrderStatus.Paid,
                    _ => OrderStatus.Shipped,
                };

                var order = new Order
                {
                    CustomerId = customer.Id,
                    ShippingAddressId = address.Id,
                    OrderDate = orderDate,
                    Status = status,
                };

                var itemCount = random.Next(1, 4);
                decimal total = 0;
                for (var i = 0; i < itemCount; i++)
                {
                    var product = productIds[random.Next(productIds.Count)];
                    var quantity = random.Next(1, 5);
                    order.Items.Add(new OrderItem { ProductId = product.Id, UnitPrice = product.Price, Quantity = quantity });
                    total += product.Price * quantity;
                }

                order.TotalAmount = total;
                db.Orders.Add(order);

                if (status is OrderStatus.Paid or OrderStatus.Shipped)
                {
                    db.Payments.Add(new Payment { Order = order, Amount = total, Method = (PaymentMethod)random.Next(0, 3), PaidAtUtc = orderDate });
                }
            }

            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            if (c % 200 == 0)
            {
                Console.WriteLine($"Seeded {c}/{customerCount} customers...");
            }
        }

        Console.WriteLine($"Done: {customerCount} customers, ~{customerCount * ordersPerCustomer} orders.");
    }
}
