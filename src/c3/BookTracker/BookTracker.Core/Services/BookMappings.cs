using BookTracker.Core.Dtos;
using BookTracker.Core.Entities;

namespace BookTracker.Core.Services;

/// <summary>Entity → DTO mapping for books, shared by the services that return books.</summary>
internal static class BookMappings
{
    /// <summary>Requires <see cref="Book.Author"/> to be loaded.</summary>
    public static BookDto ToDto(this Book book) => new(
        book.Id,
        book.Title,
        new AuthorDto(book.Author!.Id, book.Author.Name),
        book.Isbn,
        book.TotalPages,
        book.Genre,
        book.CreatedAt);
}
