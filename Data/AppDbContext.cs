using Microsoft.EntityFrameworkCore;
using SignalRTask.Models;

namespace SignalRTask.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<AppUser> Users => Set<AppUser>();

    public DbSet<StoredChatMessage> Messages => Set<StoredChatMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AppUser>(entity =>
        {
            entity.HasIndex(u => u.Username).IsUnique();
            entity.Property(u => u.Username).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<StoredChatMessage>(entity =>
        {
            entity.HasIndex(m => new { m.RoomName, m.CreatedAt });
            entity.HasIndex(m => new { m.SenderUserId, m.RecipientUserId, m.CreatedAt });
            entity.Property(m => m.SenderUsername).HasMaxLength(64).IsRequired();
            entity.Property(m => m.Text).HasMaxLength(1000).IsRequired();
        });
    }   
}