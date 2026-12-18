using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OrderDb.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderStatusDateIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Orders_Status_OrderDate",
                table: "Orders",
                columns: new[] { "Status", "OrderDate" })
                .Annotation("SqlServer:Include", new[] { "CustomerId", "ShippingAddressId", "TotalAmount" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_Status_OrderDate",
                table: "Orders");
        }
    }
}
