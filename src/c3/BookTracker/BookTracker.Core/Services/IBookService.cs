using BookTracker.Core.Dtos;

namespace BookTracker.Core.Services;

public interface IBookService
{
    Task<IReadOnlyList<BookDto>> GetAllAsync(CancellationToken ct = default);

    Task<BookDto?> GetByIdAsync(int id, CancellationToken ct = default);

    Task<IReadOnlyList<BookDto>> SearchAsync(string term, CancellationToken ct = default);

    Task<BookMutationResult> CreateAsync(CreateBookRequest request, CancellationToken ct = default);

    /// <summary>Blocked while the book is checked out — no changes at all, even unchanged values.</summary>
    Task<BookMutationResult> UpdateAsync(int id, UpdateBookRequest request, CancellationToken ct = default);

    /// <summary>Soft-deletes the book. Blocked while the book is checked out.</summary>
    Task<BookDeleteStatus> DeleteAsync(int id, CancellationToken ct = default);
}
