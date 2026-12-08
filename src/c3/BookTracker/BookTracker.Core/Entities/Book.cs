namespace BookTracker.Core.Entities;

/// <summary>
/// A book in the catalog. Its readings (checkouts) are tracked in <see cref="ReadingProgress"/>.
/// </summary>
public class Book
{
    public int Id { get; set; }

    public string Title { get; set; } = string.Empty;

    public int AuthorId { get; set; }

    public Author? Author { get; set; }

    public string? Isbn { get; set; }

    public int TotalPages { get; set; }

    public string? Genre { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the book was soft-deleted; <c>null</c> while active. Deleted books are hidden from all queries.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
}
