using Microsoft.EntityFrameworkCore;
using System.Reflection.Emit;

namespace PushNotificationsApi;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();

    public DbSet<PushSubscriptionEntity> PushSubscriptions => Set<PushSubscriptionEntity>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Name).HasMaxLength(120).IsRequired();
            entity.Property(u => u.Email).HasMaxLength(200).IsRequired();
            entity.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<PushSubscriptionEntity>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.Endpoint).IsRequired();
            entity.Property(s => s.P256dh).IsRequired();
            entity.Property(s => s.Auth).IsRequired();
            entity.HasIndex(s => new { s.UserId, s.Endpoint }).IsUnique();

            entity.HasOne(s => s.User)
                .WithMany(u => u.Subscriptions)
                .HasForeignKey(s => s.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}