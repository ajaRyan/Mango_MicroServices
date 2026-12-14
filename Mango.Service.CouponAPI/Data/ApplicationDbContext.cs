using Mango.Service.CouponAPI.Models;
using Microsoft.EntityFrameworkCore;

namespace Mango.Service.CouponAPI.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {

        }
        public DbSet<Coupon> Coupons { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            if (Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
            {
                modelBuilder.HasDefaultSchema("coupon");
            }

            modelBuilder.Entity<Coupon>()
                .HasIndex(c => c.CouponCode);

            modelBuilder.Entity<Coupon>().HasData
                (
                    new Coupon
                    {
                        CouponId = 1,
                        CouponCode = "DISCOUNT10",
                        DiscountAmount = 10.0,
                        MinDiscount = 100
                    },
                    new Coupon
                    {
                        CouponId = 2,
                        CouponCode = "DISCOUNT20",
                        DiscountAmount = 20.0,
                        MinDiscount = 200
                    }
                );

        }
    }
}
