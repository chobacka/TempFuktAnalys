using Microsoft.EntityFrameworkCore;
using TempFuktAnalys.Models;

namespace TempFuktAnalys.Data
{

    /// Hanterar kopplingen till SQL Server

    public class TempFuktContext : DbContext
    {
        public DbSet<WeatherData> WeatherData { get; set; }

        public TempFuktContext(DbContextOptions<TempFuktContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.Entity<WeatherData>(entity =>
            {
                entity.ToTable("TempFuktData");
                entity.HasKey(e => e.Id);

                // Index för snabbare sökning
                entity.HasIndex(e => e.Datum);
                entity.HasIndex(e => e.Plats);
            });
        }
    }
}