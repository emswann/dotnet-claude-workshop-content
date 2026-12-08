using BookTracker.Core.Domain;
using BookTracker.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace BookTracker.Data;

public class BookTrackerDbContext : DbContext
{
    public BookTrackerDbContext(DbContextOptions<BookTrackerDbContext> options)
        : base(options)
    {
    }

    public DbSet<Author> Authors => Set<Author>();

    public DbSet<Book> Books => Set<Book>();

    public DbSet<Review> Reviews => Set<Review>();

    public DbSet<ReadingProgress> ReadingProgress => Set<ReadingProgress>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Author>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.Name).IsRequired().HasMaxLength(300);

            // Soft delete: deleted authors are invisible to normal queries.
            entity.HasQueryFilter(a => a.DeletedAt == null);
        });

        modelBuilder.Entity<Book>(entity =>
        {
            entity.HasKey(b => b.Id);
            entity.Property(b => b.Title).IsRequired().HasMaxLength(500);
            entity.Property(b => b.Isbn).HasMaxLength(20);
            entity.Property(b => b.Genre).HasMaxLength(100);

            entity.HasOne(b => b.Author)
                .WithMany(a => a.Books)
                .HasForeignKey(b => b.AuthorId)
                .OnDelete(DeleteBehavior.Restrict);

            // Soft delete: deleted books are invisible to normal queries.
            entity.HasQueryFilter(b => b.DeletedAt == null);
        });

        modelBuilder.Entity<Review>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Reviewer).IsRequired().HasMaxLength(200);
            entity.Property(r => r.Body).IsRequired().HasMaxLength(4000);

            entity.HasOne(r => r.Book)
                .WithMany()
                .HasForeignKey(r => r.BookId)
                .OnDelete(DeleteBehavior.Cascade);

            // Hide reviews of soft-deleted books, consistent with Book's filter.
            entity.HasQueryFilter(r => r.Book!.DeletedAt == null);
        });

        modelBuilder.Entity<ReadingProgress>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.Status).HasConversion<string>().HasMaxLength(20);

            // History must survive: books are soft-deleted, and a hard delete must not wipe readings.
            entity.HasOne(r => r.Book)
                .WithMany()
                .HasForeignKey(r => r.BookId)
                .OnDelete(DeleteBehavior.Restrict);

            // At most one open reading (checkout) per book; closed readings are unlimited history.
            entity.HasIndex(r => r.BookId)
                .IsUnique()
                .HasFilter($"\"Status\" IN ('{nameof(ReadingStatus.WantToRead)}', '{nameof(ReadingStatus.Reading)}')")
                .HasDatabaseName("IX_ReadingProgress_BookId_Open");

            // Hide readings of soft-deleted books, consistent with Book's filter.
            entity.HasQueryFilter(r => r.Book!.DeletedAt == null);
        });

        modelBuilder.Entity<Author>().HasData(SeedData.Authors);
        modelBuilder.Entity<Book>().HasData(SeedData.Books);
        modelBuilder.Entity<Review>().HasData(SeedData.Reviews);
    }
}
