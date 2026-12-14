using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mango.Service.ShoppingCartApi.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CartDetails_CartHeaderId",
                schema: "cart",
                table: "CartDetails");

            migrationBuilder.CreateIndex(
                name: "IX_CartHeaders_UserId",
                schema: "cart",
                table: "CartHeaders",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_CartDetails_CartHeaderId_ProductId",
                schema: "cart",
                table: "CartDetails",
                columns: new[] { "CartHeaderId", "ProductId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CartHeaders_UserId",
                schema: "cart",
                table: "CartHeaders");

            migrationBuilder.DropIndex(
                name: "IX_CartDetails_CartHeaderId_ProductId",
                schema: "cart",
                table: "CartDetails");

            migrationBuilder.CreateIndex(
                name: "IX_CartDetails_CartHeaderId",
                schema: "cart",
                table: "CartDetails",
                column: "CartHeaderId");
        }
    }
}
