using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mango.Service.OrderApi.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_OrderHeader_UserId_Status",
                schema: "orders",
                table: "OrderHeader",
                columns: new[] { "UserId", "Status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_OrderHeader_UserId_Status",
                schema: "orders",
                table: "OrderHeader");
        }
    }
}
