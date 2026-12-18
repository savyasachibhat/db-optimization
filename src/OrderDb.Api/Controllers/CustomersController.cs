using OrderDb.Api.Data;
using OrderDb.Api.Models.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace OrderDb.Api.Controllers;

[ApiController]
[Route("api/customers")]
public class CustomersController(AppDbContext db) : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<ActionResult<CustomerResponse>> GetById(int id)
    {
        var customer = await db.Customers.Include(c => c.Addresses).FirstOrDefaultAsync(c => c.Id == id);
        if (customer is null)
        {
            return NotFound();
        }

        return new CustomerResponse(
            customer.Id, customer.Email, customer.FirstName, customer.LastName,
            customer.Addresses.Select(a => new AddressResponse(a.Id, a.Type.ToString(), a.Line1, a.City, a.State, a.PostalCode, a.Country)).ToList());
    }
}
