using BookTracker.Core.Dtos;
using BookTracker.Core.Entities;
using BookTracker.Core.Interfaces;
using BookTracker.Core.Services;

namespace BookTracker.Tests;

public class BookServiceTests
{
    [Fact]
    public async Task CreateAsync_WithExistingAuthor_MapsRequestAndReturnsDto()
    {
        var books = new InMemoryBookRepository();
        var authors = new InMemoryAuthorRepository();
        await authors.AddAsync(new Author { Name = "Martin Fowler" });
        var service = new BookService(books, authors, new StubReadingRepository(), TimeProvider.System);

        var result = await service.CreateAsync(
            new CreateBookRequest("Refactoring", AuthorId: 1, "9780134757599", 448, "Software"));

        Assert.Equal(BookMutationStatus.Success, result.Status);
        Assert.NotNull(result.Book);
        Assert.Equal("Refactoring", result.Book!.Title);
        Assert.Equal("Martin Fowler", result.Book.Author.Name);
        Assert.Single(await service.GetAllAsync());
    }

    [Fact]
    public async Task CreateAsync_WithUnknownAuthor_ReturnsAuthorNotFound()
    {
        var service = new BookService(
            new InMemoryBookRepository(), new InMemoryAuthorRepository(), new StubReadingRepository(), TimeProvider.System);

        var result = await service.CreateAsync(
            new CreateBookRequest("Orphan", AuthorId: 999, null, 100, null));

        Assert.Equal(BookMutationStatus.AuthorNotFound, result.Status);
        Assert.Null(result.Book);
    }

    // ---- Checked-out rules (specs/reading-progress.md §4) ----

    [Fact]
    public async Task UpdateAsync_WhileCheckedOut_ReturnsCheckedOut_AndChangesNothing()
    {
        var (service, readings) = await ServiceWithOneBookAsync();
        readings.Open = true;

        var result = await service.UpdateAsync(1, new UpdateBookRequest("Renamed", 1, null, 999, null));

        Assert.Equal(BookMutationStatus.CheckedOut, result.Status);
        var book = await service.GetByIdAsync(1);
        Assert.Equal("Refactoring", book!.Title);
        Assert.Equal(448, book.TotalPages);
    }

    [Fact]
    public async Task UpdateAsync_WhileCheckedOut_WithUnchangedValues_IsStillRejected()
    {
        var (service, readings) = await ServiceWithOneBookAsync();
        readings.Open = true;

        var result = await service.UpdateAsync(1, new UpdateBookRequest("Refactoring", 1, null, 448, null));

        Assert.Equal(BookMutationStatus.CheckedOut, result.Status);
    }

    [Fact]
    public async Task DeleteAsync_WhileCheckedOut_ReturnsCheckedOut_AndKeepsTheBook()
    {
        var (service, readings) = await ServiceWithOneBookAsync();
        readings.Open = true;

        Assert.Equal(BookDeleteStatus.CheckedOut, await service.DeleteAsync(1));
        Assert.NotNull(await service.GetByIdAsync(1));
    }

    [Fact]
    public async Task UpdateAndDelete_SucceedOnceNoLongerCheckedOut()
    {
        var (service, readings) = await ServiceWithOneBookAsync();
        readings.Open = false;

        var update = await service.UpdateAsync(1, new UpdateBookRequest("Refactoring 2e", 1, null, 448, null));
        Assert.Equal(BookMutationStatus.Success, update.Status);
        Assert.Equal(BookDeleteStatus.Deleted, await service.DeleteAsync(1));
    }

    [Fact]
    public async Task DeleteAsync_UnknownBook_ReturnsNotFound()
    {
        var (service, _) = await ServiceWithOneBookAsync();

        Assert.Equal(BookDeleteStatus.NotFound, await service.DeleteAsync(999));
    }

    private static async Task<(BookService Service, StubReadingRepository Readings)> ServiceWithOneBookAsync()
    {
        var authors = new InMemoryAuthorRepository();
        await authors.AddAsync(new Author { Name = "Martin Fowler" });
        var readings = new StubReadingRepository();
        var service = new BookService(new InMemoryBookRepository(), authors, readings, TimeProvider.System);
        await service.CreateAsync(new CreateBookRequest("Refactoring", 1, null, 448, null));
        return (service, readings);
    }

    /// <summary>Only answers "is the book checked out?" — the one thing BookService asks.</summary>
    private sealed class StubReadingRepository : IReadingProgressRepository
    {
        public bool Open { get; set; }

        public Task<bool> HasOpenAsync(int bookId, CancellationToken ct = default) => Task.FromResult(Open);

        public Task<ReadingProgress?> GetOpenAsync(int bookId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<ReadingProgress>> GetHistoryAsync(int bookId, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<Book>> GetAvailableBooksAsync(CancellationToken ct = default) => throw new NotSupportedException();
        public Task<bool> TryAddAsync(ReadingProgress reading, CancellationToken ct = default) => throw new NotSupportedException();
        public Task UpdateAsync(ReadingProgress reading, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class InMemoryBookRepository : IBookRepository
    {
        private readonly List<Book> _books = [];
        private int _nextId = 1;

        public Task<IReadOnlyList<Book>> GetAllAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Book>>(_books);

        public Task<Book?> GetByIdAsync(int id, CancellationToken ct = default)
            => Task.FromResult(_books.FirstOrDefault(b => b.Id == id));

        public Task<IReadOnlyList<Book>> SearchByTitleAsync(string term, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Book>>(
                _books.Where(b => b.Title.Contains(term, StringComparison.OrdinalIgnoreCase)).ToList());

        public Task AddAsync(Book book, CancellationToken ct = default)
        {
            book.Id = _nextId++;
            _books.Add(book);
            return Task.CompletedTask;
        }

        public Task<bool> UpdateAsync(Book book, CancellationToken ct = default) => Task.FromResult(true);

        public Task<bool> DeleteAsync(int id, CancellationToken ct = default)
            => Task.FromResult(_books.RemoveAll(b => b.Id == id) > 0);
    }

    private sealed class InMemoryAuthorRepository : IAuthorRepository
    {
        private readonly List<Author> _authors = [];
        private int _nextId = 1;

        public Task<IReadOnlyList<Author>> GetAllAsync(CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Author>>(_authors);

        public Task<Author?> GetByIdAsync(int id, CancellationToken ct = default)
            => Task.FromResult(_authors.FirstOrDefault(a => a.Id == id));

        public Task AddAsync(Author author, CancellationToken ct = default)
        {
            author.Id = _nextId++;
            _authors.Add(author);
            return Task.CompletedTask;
        }

        public Task<bool> UpdateAsync(Author author, CancellationToken ct = default) => Task.FromResult(true);

        public Task<bool> DeleteAsync(int id, CancellationToken ct = default)
            => Task.FromResult(_authors.RemoveAll(a => a.Id == id) > 0);

        public Task<bool> HasBooksAsync(int authorId, CancellationToken ct = default) => Task.FromResult(false);
    }
}
