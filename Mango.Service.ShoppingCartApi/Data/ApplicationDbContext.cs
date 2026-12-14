using Mango.Service.ShoppingCartApi.Models;
using Microsoft.EntityFrameworkCore;

namespace Mango.Service.ShoppingCartApi.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
        {

        }
        public DbSet<CartHeader> CartHeaders { get; set; }
        public DbSet<CartDetails> CartDetails { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            if (Database.ProviderName?.Contains("Npgsql", StringComparison.OrdinalIgnoreCase) == true)
            {
                modelBuilder.HasDefaultSchema("cart");
            }

            modelBuilder.Entity<CartHeader>()
                .HasIndex(h => h.UserId);

            modelBuilder.Entity<CartDetails>()
                .HasIndex(d => new { d.CartHeaderId, d.ProductId });
        }
    }
}
