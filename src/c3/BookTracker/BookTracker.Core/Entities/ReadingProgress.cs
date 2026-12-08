using BookTracker.Core.Domain;

namespace BookTracker.Core.Entities;

/// <summary>
/// One reading (checkout) of a book. A book has many readings over time but at most one open at once.
/// Total pages are not stored — they come from <see cref="Book.TotalPages"/>, which cannot change while
/// the book is checked out. State changes go through <see cref="ReadingProgressRules"/>.
/// </summary>
public class ReadingProgress
{
    public int Id { get; set; }

    public int BookId { get; set; }

    public Book? Book { get; set; }

    public ReadingStatus Status { get; set; }

    public int CurrentPage { get; set; }

    public DateOnly? StartedOn { get; set; }

    /// <summary>Set when the reading closes, whether <see cref="ReadingStatus.Completed"/> or <see cref="ReadingStatus.Returned"/>.</summary>
    public DateOnly? EndedOn { get; set; }
}
