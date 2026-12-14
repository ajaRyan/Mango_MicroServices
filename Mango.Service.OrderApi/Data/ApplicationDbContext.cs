using Mango.Service.OrderApi.Models;
using Microsoft.EntityFrameworkCore;

namespace Mango.Service.OrderApi.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {

        }
        public DbSet<OrderHeader> OrderHeader { get; set; }
        public DbSet<OrderDetails> OrderDetails { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            if (Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
            {
                modelBuilder.HasDefaultSchema("orders");
            }

            modelBuilder.Entity<OrderHeader>()
                .HasIndex(o => new { o.UserId, o.Status });
        }
    }
}
