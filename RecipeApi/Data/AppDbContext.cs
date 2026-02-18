using Microsoft.EntityFrameworkCore;
using RecipeApi.Models;

namespace RecipeApi.Data;

public class AppDbContext : DbContext
{
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Recipe>()
            .HasIndex(r => r.Url)
            .IsUnique();
    }
}