using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Mango.Service.CouponAPI.Migrations
{
    /// <inheritdoc />
    public partial class AddPerformanceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Coupons_CouponCode",
                schema: "coupon",
                table: "Coupons",
                column: "CouponCode");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Coupons_CouponCode",
                schema: "coupon",
                table: "Coupons");
        }
    }
}
