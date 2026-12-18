namespace OrderDb.Api.Models.Dtos;

public record AddressResponse(int Id, string Type, string Line1, string City, string State, string PostalCode, string Country);

public record CustomerResponse(int Id, string Email, string FirstName, string LastName, IReadOnlyList<AddressResponse> Addresses);
