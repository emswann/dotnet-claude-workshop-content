using BookTracker.Core.Dtos;
using BookTracker.Core.Services;
using BookTracker.Data;
using BookTracker.Data.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace BookTracker.Tests;

/// <summary>
/// Soft delete (specs/soft-delete.md). Uses real repositories against SQLite in-memory because the
/// soft-delete query filters are EF Core behavior that fake repositories can't exercise.
/// Each step uses a fresh DbContext, mirroring one request per scope in the API.
/// Seed data: books 1–5, each by author 1–5 respectively; book 1 has two reviews.
/// </summary>
public sealed class SoftDeleteTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly FixedTimeProvider _clock = new(Now);

    public SoftDeleteTests()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task DeleteBook_HidesItFromGetAndList_ButKeepsTheRow()
    {
        Assert.Equal(BookDeleteStatus.Deleted, await BookService().DeleteAsync(1));

        Assert.Null(await BookService().GetByIdAsync(1));
        Assert.DoesNotContain(await BookService().GetAllAsync(), b => b.Id == 1);

        using var db = NewContext();
        var row = await db.Books.IgnoreQueryFilters().SingleAsync(b => b.Id == 1);
        Assert.Equal(Now, row.DeletedAt);
    }

    [Fact]
    public async Task DeleteBook_Twice_SecondReturnsNotFound()
    {
        Assert.Equal(BookDeleteStatus.Deleted, await BookService().DeleteAsync(1));
        Assert.Equal(BookDeleteStatus.NotFound, await BookService().DeleteAsync(1));
    }

    [Fact]
    public async Task DeleteBook_HidesItsReviews_ButKeepsThem()
    {
        await BookService().DeleteAsync(1);

        using (var db = NewContext())
        {
            Assert.Empty(await new ReviewRepository(db).GetForBookAsync(1));
        }

        using (var db = NewContext())
        {
            Assert.Equal(2, await db.Reviews.IgnoreQueryFilters().CountAsync(r => r.BookId == 1));
        }
    }

    [Fact]
    public async Task DeleteAuthor_WithActiveBook_IsBlocked()
    {
        Assert.Equal(AuthorDeleteStatus.HasBooks, await AuthorService().DeleteAsync(1));
        Assert.NotNull(await AuthorService().GetByIdAsync(1));
    }

    [Fact]
    public async Task DeleteAuthor_WhoseBooksAreAllDeleted_Succeeds_AndKeepsTheRow()
    {
        await BookService().DeleteAsync(1);

        Assert.Equal(AuthorDeleteStatus.Deleted, await AuthorService().DeleteAsync(1));

        Assert.Null(await AuthorService().GetByIdAsync(1));
        Assert.DoesNotContain(await AuthorService().GetAllAsync(), a => a.Id == 1);
        using var db = NewContext();
        var row = await db.Authors.IgnoreQueryFilters().SingleAsync(a => a.Id == 1);
        Assert.Equal(Now, row.DeletedAt);
    }

    [Fact]
    public async Task DeleteAuthor_Twice_SecondReturnsNotFound()
    {
        await BookService().DeleteAsync(1);
        await AuthorService().DeleteAsync(1);

        Assert.Equal(AuthorDeleteStatus.NotFound, await AuthorService().DeleteAsync(1));
    }

    [Fact]
    public async Task CreateBook_WithDeletedAuthor_ReturnsAuthorNotFound()
    {
        await BookService().DeleteAsync(1);
        await AuthorService().DeleteAsync(1);

        var result = await BookService().CreateAsync(new CreateBookRequest("New", 1, null, 100, null));

        Assert.Equal(BookMutationStatus.AuthorNotFound, result.Status);
    }

    [Fact]
    public async Task UpdateBook_ToDeletedAuthor_ReturnsAuthorNotFound()
    {
        await BookService().DeleteAsync(1);
        await AuthorService().DeleteAsync(1);

        var result = await BookService().UpdateAsync(2, new UpdateBookRequest("Clean Code", 1, null, 464, null));

        Assert.Equal(BookMutationStatus.AuthorNotFound, result.Status);
    }

    [Fact]
    public async Task UpdateBook_ThatIsDeleted_ReturnsBookNotFound()
    {
        await BookService().DeleteAsync(2);

        var result = await BookService().UpdateAsync(2, new UpdateBookRequest("Clean Code", 2, null, 464, null));

        Assert.Equal(BookMutationStatus.BookNotFound, result.Status);
    }

    private BookTrackerDbContext NewContext() =>
        new(new DbContextOptionsBuilder<BookTrackerDbContext>().UseSqlite(_connection).Options);

    // Each call gets its own context — the service is used for one operation, like one API request.
    private BookService BookService()
    {
        var db = NewContext();
        return new BookService(
            new BookRepository(db, _clock), new AuthorRepository(db, _clock), new ReadingProgressRepository(db), _clock);
    }

    private AuthorService AuthorService() => new(new AuthorRepository(NewContext(), _clock));

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
