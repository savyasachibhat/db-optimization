using OrderDb.Api.Data;
using OrderDb.Api.Models.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace OrderDb.Api.Controllers;

[ApiController]
[Route("api/products")]
public class ProductsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductResponse>>> GetAll()
    {
        var products = await db.Products
            .Select(p => new ProductResponse(p.Id, p.Sku, p.Name, p.Price, p.StockQuantity, p.Category.Name))
            .ToListAsync();

        return products;
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProductResponse>> GetById(int id)
    {
        var product = await db.Products
            .Where(p => p.Id == id)
            .Select(p => new ProductResponse(p.Id, p.Sku, p.Name, p.Price, p.StockQuantity, p.Category.Name))
            .FirstOrDefaultAsync();

        return product is null ? NotFound() : product;
    }
}
