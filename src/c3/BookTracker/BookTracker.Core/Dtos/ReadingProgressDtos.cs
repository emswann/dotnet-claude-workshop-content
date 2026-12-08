namespace BookTracker.Core.Dtos;

/// <summary>
/// One reading (checkout) of a book. <c>Status</c> is the status name ("WantToRead", "Reading",
/// "Completed", "Returned"). <c>TotalPages</c> comes from the book.
/// </summary>
public record ReadingProgressDto(
    int Id,
    int BookId,
    string Status,
    int CurrentPage,
    int TotalPages,
    DateOnly? StartedOn,
    DateOnly? EndedOn);

/// <summary>
/// Progress update for the open reading. Both fields optional, but at least one is required.
/// <c>Status</c> may only be "Completed" (case-insensitive); return a book with DELETE.
/// </summary>
public record UpdateReadingProgressRequest(int? CurrentPage, string? Status);
