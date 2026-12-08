namespace BookTracker.Core.Domain;

/// <summary>
/// Status of a single reading (checkout) of a book. <see cref="WantToRead"/> and <see cref="Reading"/>
/// are open — the book is checked out. <see cref="Completed"/> and <see cref="Returned"/> are closed
/// and terminal for that reading; reading the book again starts a new reading.
/// </summary>
public enum ReadingStatus
{
    WantToRead,
    Reading,
    Completed,
    Returned,
}

public static class ReadingStatusExtensions
{
    public static bool IsOpen(this ReadingStatus status)
        => status is ReadingStatus.WantToRead or ReadingStatus.Reading;
}
