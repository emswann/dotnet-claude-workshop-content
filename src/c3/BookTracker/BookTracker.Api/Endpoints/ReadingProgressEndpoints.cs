using BookTracker.Core.Dtos;
using BookTracker.Core.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace BookTracker.Api.Endpoints;

/// <summary>
/// Checking books out, tracking reading progress, returning books, and reading history
/// (specs/reading-progress.md §2). Handlers are thin: rules live in IReadingProgressService.
/// Every error is a ProblemDetails with a message.
/// </summary>
public static class ReadingProgressEndpoints
{
    public static IEndpointRouteBuilder MapReadingProgressEndpoints(this IEndpointRouteBuilder app)
    {
        // Books that can be requested: active and not checked out.
        app.MapGet("/api/books/available", async (IReadingProgressService service, CancellationToken ct) =>
                TypedResults.Ok(await service.GetAvailableBooksAsync(ct)))
            .WithTags("Reading progress");

        var group = app.MapGroup("/api/books/{id:int}/reading-progress").WithTags("Reading progress");

        // Request (check out) the book.
        group.MapPost("/", async Task<Results<Created<ReadingProgressDto>, ProblemHttpResult>> (
            int id, IReadingProgressService service, CancellationToken ct) =>
        {
            var result = await service.RequestAsync(id, ct);
            return result.Outcome == ReadingProgressOutcome.Success
                ? TypedResults.Created($"/api/books/{id}/reading-progress", result.Reading!)
                : ToProblem(result);
        });

        // The open reading.
        group.MapGet("/", async Task<Results<Ok<ReadingProgressDto>, ProblemHttpResult>> (
            int id, IReadingProgressService service, CancellationToken ct) =>
            ToOkOrProblem(await service.GetOpenAsync(id, ct)));

        // Update progress on the open reading.
        group.MapPut("/", async Task<Results<Ok<ReadingProgressDto>, ProblemHttpResult>> (
            int id, UpdateReadingProgressRequest request, IReadingProgressService service, CancellationToken ct) =>
            ToOkOrProblem(await service.UpdateAsync(id, request, ct)));

        // Return the book early.
        group.MapDelete("/", async Task<Results<Ok<ReadingProgressDto>, ProblemHttpResult>> (
            int id, IReadingProgressService service, CancellationToken ct) =>
            ToOkOrProblem(await service.ReturnAsync(id, ct)));

        // All readings, newest first.
        group.MapGet("/history", async Task<Results<Ok<IReadOnlyList<ReadingProgressDto>>, ProblemHttpResult>> (
            int id, IReadingProgressService service, CancellationToken ct) =>
        {
            var history = await service.GetHistoryAsync(id, ct);
            return history is null
                ? Problem(StatusCodes.Status404NotFound, "Book not found", $"Book {id} does not exist.")
                : TypedResults.Ok(history);
        });

        return app;
    }

    private static Results<Ok<ReadingProgressDto>, ProblemHttpResult> ToOkOrProblem(ReadingProgressResult result)
        => result.Outcome == ReadingProgressOutcome.Success ? TypedResults.Ok(result.Reading!) : ToProblem(result);

    private static ProblemHttpResult ToProblem(ReadingProgressResult result) => result.Outcome switch
    {
        ReadingProgressOutcome.BookNotFound => Problem(StatusCodes.Status404NotFound, "Book not found", result.Error),
        ReadingProgressOutcome.NoOpenReading => Problem(StatusCodes.Status404NotFound, "Book is not checked out", result.Error),
        ReadingProgressOutcome.CheckedOut => Problem(StatusCodes.Status409Conflict, "Book is checked out", result.Error),
        ReadingProgressOutcome.Invalid => Problem(StatusCodes.Status400BadRequest, "Reading progress rule violated", result.Error),
        _ => throw new InvalidOperationException($"Unexpected outcome {result.Outcome}."),
    };

    private static ProblemHttpResult Problem(int status, string title, string? detail)
        => TypedResults.Problem(statusCode: status, title: title, detail: detail);
}
