using BookTracker.Core.Entities;

namespace BookTracker.Core.Domain;

/// <summary>Outcome of applying a reading rule: success, or a message explaining the violation.</summary>
public readonly record struct RuleResult(bool Succeeded, string? Error)
{
    public static RuleResult Ok() => new(true, null);

    public static RuleResult Fail(string error) => new(false, error);
}

/// <summary>
/// Business rules for a reading (specs/reading-progress.md §4). Pure functions: no persistence and no
/// clock — callers pass <c>today</c> so the rules are deterministic and easy to test.
/// "Is the book already checked out?" needs the database, so the service checks that, not these rules.
/// </summary>
public static class ReadingProgressRules
{
    /// <summary>The only status a client may send on update; Returned goes through Return.</summary>
    private const string CompletedStatus = nameof(ReadingStatus.Completed);

    /// <summary>Requests (checks out) a book: a new reading in <see cref="ReadingStatus.WantToRead"/> at page 0.</summary>
    public static RuleResult TryStart(int bookId, int totalPages, out ReadingProgress? reading)
    {
        reading = null;
        if (totalPages <= 0)
        {
            return RuleResult.Fail("Book has no pages and cannot be requested.");
        }

        reading = new ReadingProgress
        {
            BookId = bookId,
            Status = ReadingStatus.WantToRead,
            CurrentPage = 0,
        };
        return RuleResult.Ok();
    }

    /// <summary>
    /// Applies a progress update to an open reading. The status follows the page: page &gt; 0 means
    /// Reading, page == totalPages means Completed. A client can also send status "Completed" to finish
    /// early, which forces the page to totalPages.
    /// </summary>
    public static RuleResult ApplyUpdate(
        ReadingProgress reading, int totalPages, int? currentPage, string? status, DateOnly today)
    {
        if (!reading.Status.IsOpen())
        {
            return RuleResult.Fail($"Reading is {reading.Status} and can no longer change.");
        }

        if (currentPage is null && status is null)
        {
            return RuleResult.Fail("Provide currentPage, status, or both.");
        }

        if (status is not null && !string.Equals(status, CompletedStatus, StringComparison.OrdinalIgnoreCase))
        {
            return RuleResult.Fail($"Status '{status}' cannot be set here. Only '{CompletedStatus}' is allowed; return a book with DELETE.");
        }

        if (currentPage is < 0 || currentPage > totalPages)
        {
            return RuleResult.Fail($"currentPage must be between 0 and {totalPages}.");
        }

        if (status is not null || currentPage == totalPages)
        {
            reading.Status = ReadingStatus.Completed;
            reading.CurrentPage = totalPages;
            reading.StartedOn ??= today;
            reading.EndedOn = today;
            return RuleResult.Ok();
        }

        // currentPage is non-null here: status was null, so the null/null case already failed above.
        var page = currentPage!.Value;
        if (page > 0 && reading.Status == ReadingStatus.WantToRead)
        {
            reading.Status = ReadingStatus.Reading;
            reading.StartedOn = today;
        }

        reading.CurrentPage = page;
        return RuleResult.Ok();
    }

    /// <summary>Returns the book early: closes the open reading as <see cref="ReadingStatus.Returned"/>, keeping the page reached.</summary>
    public static RuleResult Return(ReadingProgress reading, DateOnly today)
    {
        if (!reading.Status.IsOpen())
        {
            return RuleResult.Fail($"Reading is {reading.Status} and can no longer change.");
        }

        reading.Status = ReadingStatus.Returned;
        reading.EndedOn = today;
        return RuleResult.Ok();
    }
}
