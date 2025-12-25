using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mango.Service.OrderApi.Migrations
{
    /// <inheritdoc />
    public partial class ChangePropName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "Price",
                table: "OrderDetails",
                newName: "ProductPrice");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "ProductPrice",
                table: "OrderDetails",
                newName: "Price");
        }
    }
}
