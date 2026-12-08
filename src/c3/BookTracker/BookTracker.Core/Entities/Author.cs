namespace BookTracker.Core.Entities;

/// <summary>
/// An author. One author can have many books (one-to-many).
/// </summary>
public class Author
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>When the author was soft-deleted; <c>null</c> while active. Deleted authors are hidden from all queries.</summary>
    public DateTimeOffset? DeletedAt { get; set; }

    public ICollection<Book> Books { get; set; } = new List<Book>();
}
