using BookTracker.Core.Domain;
using BookTracker.Core.Dtos;
using BookTracker.Core.Entities;
using BookTracker.Core.Interfaces;

namespace BookTracker.Core.Services;

/// <summary>
/// Orchestrates reading progress: loads the book and its open reading, applies
/// <see cref="ReadingProgressRules"/>, and saves. Dates are UTC "today" from the injected clock.
/// </summary>
public class ReadingProgressService : IReadingProgressService
{
    private readonly IBookRepository _books;
    private readonly IReadingProgressRepository _readings;
    private readonly TimeProvider _clock;

    public ReadingProgressService(IBookRepository books, IReadingProgressRepository readings, TimeProvider clock)
    {
        _books = books;
        _readings = readings;
        _clock = clock;
    }

    public async Task<IReadOnlyList<BookDto>> GetAvailableBooksAsync(CancellationToken ct = default)
    {
        var books = await _readings.GetAvailableBooksAsync(ct);
        return books.Select(b => b.ToDto()).ToList();
    }

    public async Task<ReadingProgressResult> GetOpenAsync(int bookId, CancellationToken ct = default)
    {
        var book = await _books.GetByIdAsync(bookId, ct);
        if (book is null)
        {
            return BookNotFound(bookId);
        }

        var reading = await _readings.GetOpenAsync(bookId, ct);
        return reading is null
            ? NotCheckedOut(bookId)
            : ReadingProgressResult.Ok(ToDto(reading, book.TotalPages));
    }

    public async Task<IReadOnlyList<ReadingProgressDto>?> GetHistoryAsync(int bookId, CancellationToken ct = default)
    {
        var book = await _books.GetByIdAsync(bookId, ct);
        if (book is null)
        {
            return null;
        }

        var readings = await _readings.GetHistoryAsync(bookId, ct);
        return readings.Select(r => ToDto(r, book.TotalPages)).ToList();
    }

    public async Task<ReadingProgressResult> RequestAsync(int bookId, CancellationToken ct = default)
    {
        var book = await _books.GetByIdAsync(bookId, ct);
        if (book is null)
        {
            return BookNotFound(bookId);
        }

        if (await _readings.HasOpenAsync(bookId, ct))
        {
            return AlreadyCheckedOut(bookId);
        }

        var rule = ReadingProgressRules.TryStart(bookId, book.TotalPages, out var reading);
        if (!rule.Succeeded)
        {
            return ReadingProgressResult.Fail(ReadingProgressOutcome.Invalid, rule.Error!);
        }

        // A concurrent request may have checked the book out since HasOpenAsync; the unique index catches it.
        if (!await _readings.TryAddAsync(reading!, ct))
        {
            return AlreadyCheckedOut(bookId);
        }

        return ReadingProgressResult.Ok(ToDto(reading!, book.TotalPages));
    }

    public async Task<ReadingProgressResult> UpdateAsync(
        int bookId, UpdateReadingProgressRequest request, CancellationToken ct = default)
    {
        var book = await _books.GetByIdAsync(bookId, ct);
        if (book is null)
        {
            return BookNotFound(bookId);
        }

        var reading = await _readings.GetOpenAsync(bookId, ct);
        if (reading is null)
        {
            return NotCheckedOut(bookId);
        }

        var rule = ReadingProgressRules.ApplyUpdate(reading, book.TotalPages, request.CurrentPage, request.Status, Today());
        if (!rule.Succeeded)
        {
            return ReadingProgressResult.Fail(ReadingProgressOutcome.Invalid, rule.Error!);
        }

        await _readings.UpdateAsync(reading, ct);
        return ReadingProgressResult.Ok(ToDto(reading, book.TotalPages));
    }

    public async Task<ReadingProgressResult> ReturnAsync(int bookId, CancellationToken ct = default)
    {
        var book = await _books.GetByIdAsync(bookId, ct);
        if (book is null)
        {
            return BookNotFound(bookId);
        }

        var reading = await _readings.GetOpenAsync(bookId, ct);
        if (reading is null)
        {
            return NotCheckedOut(bookId);
        }

        var rule = ReadingProgressRules.Return(reading, Today());
        if (!rule.Succeeded)
        {
            return ReadingProgressResult.Fail(ReadingProgressOutcome.Invalid, rule.Error!);
        }

        await _readings.UpdateAsync(reading, ct);
        return ReadingProgressResult.Ok(ToDto(reading, book.TotalPages));
    }

    private DateOnly Today() => DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);

    private static ReadingProgressDto ToDto(ReadingProgress r, int totalPages) => new(
        r.Id, r.BookId, r.Status.ToString(), r.CurrentPage, totalPages, r.StartedOn, r.EndedOn);

    private static ReadingProgressResult BookNotFound(int bookId)
        => ReadingProgressResult.Fail(ReadingProgressOutcome.BookNotFound, $"Book {bookId} does not exist.");

    private static ReadingProgressResult NotCheckedOut(int bookId)
        => ReadingProgressResult.Fail(ReadingProgressOutcome.NoOpenReading, $"Book {bookId} is not checked out.");

    private static ReadingProgressResult AlreadyCheckedOut(int bookId)
        => ReadingProgressResult.Fail(ReadingProgressOutcome.CheckedOut, $"Book {bookId} is already checked out.");
}
