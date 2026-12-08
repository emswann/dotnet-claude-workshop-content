using BookTracker.Core.Dtos;

namespace BookTracker.Core.Services;

public enum ReadingProgressOutcome
{
    Success,
    /// <summary>The book does not exist (or is deleted). → 404</summary>
    BookNotFound,
    /// <summary>The book exists but is not checked out. → 404</summary>
    NoOpenReading,
    /// <summary>The book is already checked out. → 409</summary>
    CheckedOut,
    /// <summary>A business rule rejected the request; see <see cref="ReadingProgressResult.Error"/>. → 400</summary>
    Invalid,
}

/// <summary>Outcome of a reading-progress operation, with the reading on success or a message on failure.</summary>
public readonly record struct ReadingProgressResult(
    ReadingProgressOutcome Outcome, ReadingProgressDto? Reading, string? Error)
{
    public static ReadingProgressResult Ok(ReadingProgressDto reading) => new(ReadingProgressOutcome.Success, reading, null);

    public static ReadingProgressResult Fail(ReadingProgressOutcome outcome, string error) => new(outcome, null, error);
}

/// <summary>Checking books out, tracking progress, returning them, and reading history (specs/reading-progress.md).</summary>
public interface IReadingProgressService
{
    /// <summary>Active books that are not checked out.</summary>
    Task<IReadOnlyList<BookDto>> GetAvailableBooksAsync(CancellationToken ct = default);

    /// <summary>The book's open reading.</summary>
    Task<ReadingProgressResult> GetOpenAsync(int bookId, CancellationToken ct = default);

    /// <summary>All readings for the book, newest first; null if the book does not exist.</summary>
    Task<IReadOnlyList<ReadingProgressDto>?> GetHistoryAsync(int bookId, CancellationToken ct = default);

    /// <summary>Checks the book out: starts a new reading in WantToRead.</summary>
    Task<ReadingProgressResult> RequestAsync(int bookId, CancellationToken ct = default);

    Task<ReadingProgressResult> UpdateAsync(int bookId, UpdateReadingProgressRequest request, CancellationToken ct = default);

    /// <summary>Returns the book early: closes the open reading as Returned.</summary>
    Task<ReadingProgressResult> ReturnAsync(int bookId, CancellationToken ct = default);
}
