using BookTracker.Core.Domain;
using BookTracker.Core.Entities;
using BookTracker.Core.Interfaces;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BookTracker.Data.Repositories;

public class ReadingProgressRepository : IReadingProgressRepository
{
    // SQLITE_CONSTRAINT_UNIQUE: the filtered unique index on open readings rejected the insert.
    private const int SqliteUniqueConstraint = 2067;

    private readonly BookTrackerDbContext _context;

    public ReadingProgressRepository(BookTrackerDbContext context)
    {
        _context = context;
    }

    public Task<ReadingProgress?> GetOpenAsync(int bookId, CancellationToken ct = default)
        => _context.ReadingProgress
            .Where(r => r.BookId == bookId)
            .Where(r => r.Status == ReadingStatus.WantToRead || r.Status == ReadingStatus.Reading)
            .FirstOrDefaultAsync(ct);

    public Task<bool> HasOpenAsync(int bookId, CancellationToken ct = default)
        => _context.ReadingProgress
            .Where(r => r.BookId == bookId)
            .AnyAsync(r => r.Status == ReadingStatus.WantToRead || r.Status == ReadingStatus.Reading, ct);

    public async Task<IReadOnlyList<ReadingProgress>> GetHistoryAsync(int bookId, CancellationToken ct = default)
        => await _context.ReadingProgress
            .AsNoTracking()
            .Where(r => r.BookId == bookId)
            .OrderByDescending(r => r.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<Book>> GetAvailableBooksAsync(CancellationToken ct = default)
        => await _context.Books
            .AsNoTracking()
            .Include(b => b.Author)
            .Where(b => !_context.ReadingProgress.Any(r =>
                r.BookId == b.Id && (r.Status == ReadingStatus.WantToRead || r.Status == ReadingStatus.Reading)))
            .OrderBy(b => b.Id)
            .ToListAsync(ct);

    public async Task<bool> TryAddAsync(ReadingProgress reading, CancellationToken ct = default)
    {
        _context.ReadingProgress.Add(reading);
        try
        {
            await _context.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteUniqueConstraint })
        {
            _context.Entry(reading).State = EntityState.Detached;
            return false;
        }
    }

    public async Task UpdateAsync(ReadingProgress reading, CancellationToken ct = default)
        => await _context.SaveChangesAsync(ct);
}
