using BookTracker.Core.Domain;
using BookTracker.Core.Entities;

namespace BookTracker.Tests;

/// <summary>Pure rule tests for a single reading (specs/reading-progress.md §4). No database.</summary>
public class ReadingProgressRulesTests
{
    private const int Total = 400;
    private static readonly DateOnly Day1 = new(2026, 12, 1);
    private static readonly DateOnly Day5 = new(2026, 12, 5);

    private static ReadingProgress Open(ReadingStatus status = ReadingStatus.WantToRead, int page = 0, DateOnly? started = null)
        => new() { BookId = 1, Status = status, CurrentPage = page, StartedOn = started };

    // ---- Start (request) ----

    [Fact]
    public void Start_CreatesWantToRead_AtPageZero_WithNoDates()
    {
        var result = ReadingProgressRules.TryStart(7, Total, out var reading);

        Assert.True(result.Succeeded);
        Assert.NotNull(reading);
        Assert.Equal(7, reading.BookId);
        Assert.Equal(ReadingStatus.WantToRead, reading.Status);
        Assert.Equal(0, reading.CurrentPage);
        Assert.Null(reading.StartedOn);
        Assert.Null(reading.EndedOn);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Start_BookWithNoPages_IsRejected(int totalPages)
    {
        var result = ReadingProgressRules.TryStart(7, totalPages, out var reading);

        Assert.False(result.Succeeded);
        Assert.NotNull(result.Error);
        Assert.Null(reading);
    }

    // ---- Update: pages ----

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(Total - 1)]
    public void Update_InRangePage_IsAccepted(int page)
    {
        var reading = Open(ReadingStatus.Reading, 10, Day1);

        var result = ReadingProgressRules.ApplyUpdate(reading, Total, page, null, Day5);

        Assert.True(result.Succeeded);
        Assert.Equal(page, reading.CurrentPage);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(Total + 1)]
    public void Update_OutOfRangePage_IsRejected_AndNothingChanges(int page)
    {
        var reading = Open(ReadingStatus.Reading, 10, Day1);

        var result = ReadingProgressRules.ApplyUpdate(reading, Total, page, null, Day5);

        Assert.False(result.Succeeded);
        Assert.Contains("between 0 and 400", result.Error);
        Assert.Equal(10, reading.CurrentPage);
        Assert.Equal(ReadingStatus.Reading, reading.Status);
    }

    [Fact]
    public void Update_EmptyBody_IsRejected()
    {
        var result = ReadingProgressRules.ApplyUpdate(Open(), Total, null, null, Day5);

        Assert.False(result.Succeeded);
    }

    // ---- Update: status transitions ----

    [Fact]
    public void Update_WantToRead_WithPages_StartsReading()
    {
        var reading = Open();

        ReadingProgressRules.ApplyUpdate(reading, Total, 25, null, Day1);

        Assert.Equal(ReadingStatus.Reading, reading.Status);
        Assert.Equal(25, reading.CurrentPage);
        Assert.Equal(Day1, reading.StartedOn);
        Assert.Null(reading.EndedOn);
    }

    [Fact]
    public void Update_WantToRead_PageZero_StaysWantToRead()
    {
        var reading = Open();

        var result = ReadingProgressRules.ApplyUpdate(reading, Total, 0, null, Day1);

        Assert.True(result.Succeeded);
        Assert.Equal(ReadingStatus.WantToRead, reading.Status);
        Assert.Null(reading.StartedOn);
    }

    [Fact]
    public void Update_Reading_KeepsStartedOn_AndCanMoveBackward()
    {
        var reading = Open(ReadingStatus.Reading, 100, Day1);

        ReadingProgressRules.ApplyUpdate(reading, Total, 50, null, Day5);

        Assert.Equal(ReadingStatus.Reading, reading.Status);
        Assert.Equal(50, reading.CurrentPage);
        Assert.Equal(Day1, reading.StartedOn);
    }

    [Fact]
    public void Update_Reading_PageZero_StaysReading()
    {
        var reading = Open(ReadingStatus.Reading, 100, Day1);

        ReadingProgressRules.ApplyUpdate(reading, Total, 0, null, Day5);

        Assert.Equal(ReadingStatus.Reading, reading.Status);
        Assert.Equal(0, reading.CurrentPage);
    }

    [Fact]
    public void Update_ReachingLastPage_Completes()
    {
        var reading = Open(ReadingStatus.Reading, 100, Day1);

        ReadingProgressRules.ApplyUpdate(reading, Total, Total, null, Day5);

        Assert.Equal(ReadingStatus.Completed, reading.Status);
        Assert.Equal(Total, reading.CurrentPage);
        Assert.Equal(Day1, reading.StartedOn);
        Assert.Equal(Day5, reading.EndedOn);
    }

    [Theory]
    [InlineData("Completed")]
    [InlineData("completed")]
    [InlineData("COMPLETED")]
    public void Update_MarkCompleted_ForcesPageToTotal(string status)
    {
        var reading = Open(ReadingStatus.Reading, 120, Day1);

        var result = ReadingProgressRules.ApplyUpdate(reading, Total, null, status, Day5);

        Assert.True(result.Succeeded);
        Assert.Equal(ReadingStatus.Completed, reading.Status);
        Assert.Equal(Total, reading.CurrentPage);
        Assert.Equal(Day5, reading.EndedOn);
    }

    [Fact]
    public void Update_MarkCompleted_OverridesASentLowerPage()
    {
        var reading = Open(ReadingStatus.Reading, 120, Day1);

        ReadingProgressRules.ApplyUpdate(reading, Total, 150, "Completed", Day5);

        Assert.Equal(Total, reading.CurrentPage);
    }

    [Fact]
    public void Update_WantToRead_StraightToCompleted_SetsBothDatesToToday()
    {
        var reading = Open();

        ReadingProgressRules.ApplyUpdate(reading, Total, null, "Completed", Day5);

        Assert.Equal(ReadingStatus.Completed, reading.Status);
        Assert.Equal(Day5, reading.StartedOn);
        Assert.Equal(Day5, reading.EndedOn);
    }

    [Theory]
    [InlineData("Reading")]
    [InlineData("WantToRead")]
    [InlineData("Returned")]
    [InlineData("Paused")]
    [InlineData("2")]
    [InlineData("")]
    public void Update_StatusOtherThanCompleted_IsRejected(string status)
    {
        var reading = Open(ReadingStatus.Reading, 10, Day1);

        var result = ReadingProgressRules.ApplyUpdate(reading, Total, null, status, Day5);

        Assert.False(result.Succeeded);
        Assert.Equal(ReadingStatus.Reading, reading.Status);
    }

    [Theory]
    [InlineData(ReadingStatus.Completed)]
    [InlineData(ReadingStatus.Returned)]
    public void Update_ClosedReading_IsRejected(ReadingStatus closed)
    {
        var reading = Open(closed, 50, Day1);

        var result = ReadingProgressRules.ApplyUpdate(reading, Total, 60, null, Day5);

        Assert.False(result.Succeeded);
        Assert.Equal(closed, reading.Status);
        Assert.Equal(50, reading.CurrentPage);
    }

    // ---- Return ----

    [Fact]
    public void Return_FromReading_ClosesAsReturned_KeepingPageAndStart()
    {
        var reading = Open(ReadingStatus.Reading, 120, Day1);

        var result = ReadingProgressRules.Return(reading, Day5);

        Assert.True(result.Succeeded);
        Assert.Equal(ReadingStatus.Returned, reading.Status);
        Assert.Equal(120, reading.CurrentPage);
        Assert.Equal(Day1, reading.StartedOn);
        Assert.Equal(Day5, reading.EndedOn);
    }

    [Fact]
    public void Return_FromWantToRead_ClosesAsReturned()
    {
        var reading = Open();

        ReadingProgressRules.Return(reading, Day5);

        Assert.Equal(ReadingStatus.Returned, reading.Status);
        Assert.Null(reading.StartedOn);
        Assert.Equal(Day5, reading.EndedOn);
    }

    [Theory]
    [InlineData(ReadingStatus.Completed)]
    [InlineData(ReadingStatus.Returned)]
    public void Return_ClosedReading_IsRejected(ReadingStatus closed)
    {
        var reading = Open(closed, 50, Day1);

        var result = ReadingProgressRules.Return(reading, Day5);

        Assert.False(result.Succeeded);
        Assert.Equal(closed, reading.Status);
    }
}
