using Microsoft.EntityFrameworkCore;

namespace PrintTrack.Data

{
    public class ApplicationDBContext : DbContext
    {
        public ApplicationDBContext(DbContextOptions<ApplicationDBContext> Options) : base(Options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
        }

        public DbSet<Models.User> Users  { get; set; }
        public DbSet<Models.Inventory> Inventory { get; set; }

        public DbSet<Models.Sales> Sales { get; set; }

        //public DbSet<Models.SalesDetails> SalesDetails { get; set; }
    }
}
