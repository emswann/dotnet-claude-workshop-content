using BookTracker.Core.Entities;

namespace BookTracker.Core.Interfaces;

/// <summary>
/// Persistence port for readings (checkouts). Implemented in the Data layer so Core stays free of EF Core.
/// "Open" means WantToRead or Reading — at most one per book.
/// </summary>
public interface IReadingProgressRepository
{
    /// <summary>The book's open reading, tracked for update; null if the book is not checked out.</summary>
    Task<ReadingProgress?> GetOpenAsync(int bookId, CancellationToken ct = default);

    Task<bool> HasOpenAsync(int bookId, CancellationToken ct = default);

    /// <summary>All readings for the book, open and closed, newest first.</summary>
    Task<IReadOnlyList<ReadingProgress>> GetHistoryAsync(int bookId, CancellationToken ct = default);

    /// <summary>Active books with no open reading, ordered by Id, with Author loaded.</summary>
    Task<IReadOnlyList<Book>> GetAvailableBooksAsync(CancellationToken ct = default);

    /// <summary>
    /// Adds a new open reading. Returns false if another open reading for the same book was saved first
    /// (the filtered unique index rejected it).
    /// </summary>
    Task<bool> TryAddAsync(ReadingProgress reading, CancellationToken ct = default);

    /// <summary>Saves changes to a reading obtained from <see cref="GetOpenAsync"/>.</summary>
    Task UpdateAsync(ReadingProgress reading, CancellationToken ct = default);
}
