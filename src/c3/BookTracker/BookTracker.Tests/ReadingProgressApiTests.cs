using System.Net;
using System.Net.Http.Json;
using BookTracker.Core.Dtos;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace BookTracker.Tests;

/// <summary>
/// End-to-end tests for specs/reading-progress.md: real HTTP through the real app, against a
/// throwaway SQLite file (migrated + seeded at startup) and a clock the test controls.
/// Seed data: books 1–5 (book 1 = 352 pages), authors 1–5.
/// </summary>
public sealed class ReadingProgressApiTests : IDisposable
{
    private static readonly DateOnly Day1 = new(2026, 12, 1);

    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"booktracker-test-{Guid.NewGuid():N}.db");
    private readonly SettableTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ReadingProgressApiTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:BookTracker", $"Data Source={_dbPath}");
            builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(_clock));
        });
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        SqliteConnection.ClearAllPools();
        File.Delete(_dbPath);
    }

    // ---- Request (POST) ----

    [Fact]
    public async Task Request_CreatesWantToRead()
    {
        var response = await _client.PostAsync("/api/books/1/reading-progress", null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("/api/books/1/reading-progress", response.Headers.Location?.ToString());
        var reading = await response.Content.ReadFromJsonAsync<ReadingProgressDto>();
        Assert.Equal("WantToRead", reading!.Status);
        Assert.Equal(0, reading.CurrentPage);
        Assert.Equal(352, reading.TotalPages);
        Assert.Null(reading.StartedOn);
        Assert.Null(reading.EndedOn);
    }

    [Fact]
    public async Task Request_WhenAlreadyCheckedOut_Is409WithMessage()
    {
        await Request(1);

        var response = await _client.PostAsync("/api/books/1/reading-progress", null);

        await AssertProblem(response, HttpStatusCode.Conflict, "already checked out");
    }

    [Fact]
    public async Task Request_UnknownBook_Is404()
    {
        var response = await _client.PostAsync("/api/books/999/reading-progress", null);

        await AssertProblem(response, HttpStatusCode.NotFound, "does not exist");
    }

    [Fact]
    public async Task Request_DeletedBook_Is404()
    {
        await _client.DeleteAsync("/api/books/1");

        var response = await _client.PostAsync("/api/books/1/reading-progress", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Request_BookWithNoPages_Is400()
    {
        var created = await _client.PostAsJsonAsync("/api/books", new CreateBookRequest("Empty", 1, null, 0, null));
        var book = await created.Content.ReadFromJsonAsync<BookDto>();

        var response = await _client.PostAsync($"/api/books/{book!.Id}/reading-progress", null);

        await AssertProblem(response, HttpStatusCode.BadRequest, "no pages");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Request_AfterReadingCloses_StartsANewReading(bool complete)
    {
        var first = await Request(1);
        if (complete)
        {
            await Update(1, new UpdateReadingProgressRequest(null, "Completed"));
        }
        else
        {
            await _client.DeleteAsync("/api/books/1/reading-progress");
        }

        var second = await Request(1);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("WantToRead", second.Status);
    }

    // ---- Update (PUT) ----

    [Fact]
    public async Task Update_WithPages_StartsReading_SettingStartedOnToday()
    {
        await Request(1);

        var reading = await Update(1, new UpdateReadingProgressRequest(40, null));

        Assert.Equal("Reading", reading.Status);
        Assert.Equal(40, reading.CurrentPage);
        Assert.Equal(Day1, reading.StartedOn);
    }

    [Fact]
    public async Task Update_ReachingLastPage_Completes_WithDatesFromTheClock()
    {
        await Request(1);
        await Update(1, new UpdateReadingProgressRequest(40, null));
        _clock.Advance(TimeSpan.FromDays(4));

        var reading = await Update(1, new UpdateReadingProgressRequest(352, null));

        Assert.Equal("Completed", reading.Status);
        Assert.Equal(Day1, reading.StartedOn);
        Assert.Equal(Day1.AddDays(4), reading.EndedOn);
    }

    [Fact]
    public async Task Update_MarkCompletedAtLowerPage_ForcesPageToTotal()
    {
        await Request(1);
        await Update(1, new UpdateReadingProgressRequest(40, null));

        var reading = await Update(1, new UpdateReadingProgressRequest(100, "completed"));

        Assert.Equal("Completed", reading.Status);
        Assert.Equal(352, reading.CurrentPage);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(353)]
    public async Task Update_PageOutOfRange_Is400WithMessage(int page)
    {
        await Request(1);

        var response = await _client.PutAsJsonAsync("/api/books/1/reading-progress", new UpdateReadingProgressRequest(page, null));

        await AssertProblem(response, HttpStatusCode.BadRequest, "between 0 and 352");
    }

    [Theory]
    [InlineData("Reading")]
    [InlineData("Returned")]
    [InlineData("Paused")]
    public async Task Update_StatusOtherThanCompleted_Is400(string status)
    {
        await Request(1);

        var response = await _client.PutAsJsonAsync("/api/books/1/reading-progress", new UpdateReadingProgressRequest(null, status));

        await AssertProblem(response, HttpStatusCode.BadRequest, "Only 'Completed'");
    }

    [Fact]
    public async Task Update_EmptyBody_Is400()
    {
        await Request(1);

        var response = await _client.PutAsJsonAsync("/api/books/1/reading-progress", new { });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Update_WhenNotCheckedOut_Is404WithMessage()
    {
        var response = await _client.PutAsJsonAsync("/api/books/1/reading-progress", new UpdateReadingProgressRequest(10, null));

        await AssertProblem(response, HttpStatusCode.NotFound, "not checked out");
    }

    [Fact]
    public async Task Update_AfterCompleted_Is404_ClosedReadingNeverChanges()
    {
        await Request(1);
        await Update(1, new UpdateReadingProgressRequest(null, "Completed"));

        var response = await _client.PutAsJsonAsync("/api/books/1/reading-progress", new UpdateReadingProgressRequest(10, null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var history = await History(1);
        Assert.Equal(352, Assert.Single(history).CurrentPage);
    }

    // ---- Return (DELETE) ----

    [Fact]
    public async Task Return_ClosesAsReturned_KeepingPage()
    {
        await Request(1);
        await Update(1, new UpdateReadingProgressRequest(120, null));
        _clock.Advance(TimeSpan.FromDays(2));

        var response = await _client.DeleteAsync("/api/books/1/reading-progress");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reading = await response.Content.ReadFromJsonAsync<ReadingProgressDto>();
        Assert.Equal("Returned", reading!.Status);
        Assert.Equal(120, reading.CurrentPage);
        Assert.Equal(Day1.AddDays(2), reading.EndedOn);
    }

    [Fact]
    public async Task Return_WhenNotCheckedOut_Is404()
    {
        var response = await _client.DeleteAsync("/api/books/1/reading-progress");

        await AssertProblem(response, HttpStatusCode.NotFound, "not checked out");
    }

    // ---- Queries ----

    [Fact]
    public async Task GetOpen_WhenNotCheckedOut_Is404()
    {
        var response = await _client.GetAsync("/api/books/1/reading-progress");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetOpen_ReturnsTheOpenReading()
    {
        await Request(1);
        await Update(1, new UpdateReadingProgressRequest(10, null));

        var reading = await _client.GetFromJsonAsync<ReadingProgressDto>("/api/books/1/reading-progress");

        Assert.Equal("Reading", reading!.Status);
        Assert.Equal(10, reading.CurrentPage);
    }

    [Fact]
    public async Task History_ListsAllReadings_NewestFirst()
    {
        await Request(1);
        await _client.DeleteAsync("/api/books/1/reading-progress");
        await Request(1);
        await Update(1, new UpdateReadingProgressRequest(null, "Completed"));
        await Request(1);

        var history = await History(1);

        Assert.Equal(["WantToRead", "Completed", "Returned"], history.Select(r => r.Status));
    }

    [Fact]
    public async Task History_UnknownBook_Is404_KnownBookWithNoReadings_IsEmpty()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/books/999/reading-progress/history")).StatusCode);
        Assert.Empty(await History(2));
    }

    [Fact]
    public async Task Available_ExcludesCheckedOutAndDeletedBooks()
    {
        await Request(1);
        await _client.DeleteAsync("/api/books/2");

        var available = await _client.GetFromJsonAsync<List<BookDto>>("/api/books/available");

        Assert.Equal([3, 4, 5], available!.Select(b => b.Id));
    }

    // ---- Checked-out rules on the book endpoints ----

    [Fact]
    public async Task BookUpdateAndDelete_WhileCheckedOut_Are409_ThenSucceedAfterReturn()
    {
        await Request(1);
        var unchanged = new UpdateBookRequest("The Pragmatic Programmer", 1, "9780201616224", 352, "Software");

        await AssertProblem(await _client.PutAsJsonAsync("/api/books/1", unchanged), HttpStatusCode.Conflict, "cannot be updated");
        await AssertProblem(await _client.DeleteAsync("/api/books/1"), HttpStatusCode.Conflict, "cannot be deleted");

        await _client.DeleteAsync("/api/books/1/reading-progress");

        Assert.Equal(HttpStatusCode.OK, (await _client.PutAsJsonAsync("/api/books/1", unchanged)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _client.DeleteAsync("/api/books/1")).StatusCode);
    }

    // ---- Helpers ----

    private async Task<ReadingProgressDto> Request(int bookId)
    {
        var response = await _client.PostAsync($"/api/books/{bookId}/reading-progress", null);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReadingProgressDto>())!;
    }

    private async Task<ReadingProgressDto> Update(int bookId, UpdateReadingProgressRequest request)
    {
        var response = await _client.PutAsJsonAsync($"/api/books/{bookId}/reading-progress", request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ReadingProgressDto>())!;
    }

    private async Task<List<ReadingProgressDto>> History(int bookId)
        => (await _client.GetFromJsonAsync<List<ReadingProgressDto>>($"/api/books/{bookId}/reading-progress/history"))!;

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode expected, string messageFragment)
    {
        Assert.Equal(expected, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Contains(messageFragment, problem!.Detail);
    }

    private sealed class SettableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
