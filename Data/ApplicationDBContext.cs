using Microsoft.EntityFrameworkCore;
using PrintTrack.Models;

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

            modelBuilder.Entity<Models.Inventory>()
               .HasOne(i => i.CategoryNavigation)
               .WithMany()
               .HasForeignKey(i => i.CategoryID)
               .OnDelete(DeleteBehavior.Restrict);


            modelBuilder.Entity<Models.SalesDetails>()
             .HasOne(sd => sd.Item)
             .WithMany()
             .HasForeignKey(sd => sd.ItemID)
             .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Models.SalesDetails>()
             .HasOne(sd => sd.Sale)
             .WithMany(s => s.SalesDetails)
             .HasForeignKey(sd => sd.SaleID)
             .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Models.Sales>()
             .HasOne(s => s.ProcessedByUser)
             .WithMany()
             .HasForeignKey(s => s.ProcessedBy)
             .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<Models.AuditLog>()
                .HasOne(log => log.User)
                .WithMany()
                .HasForeignKey(log => log.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        }

        public DbSet<Models.User> Users  { get; set; }
        public DbSet<Models.Inventory> Inventory { get; set; }
  
        public DbSet<Models.Sales> Sales { get; set; }

        public DbSet<Models.SalesDetails> SalesDetails { get; set; }
        public DbSet<Models.Category> Categories { get; set; }
        public DbSet<MFASettings> MFASettings { get; set; }

        public DbSet<MFAVerificationAttempt> MFAVerificationAttempts { get; set; }
        public DbSet<Models.AuditLog> AuditLogs { get; set; }
    }
}
