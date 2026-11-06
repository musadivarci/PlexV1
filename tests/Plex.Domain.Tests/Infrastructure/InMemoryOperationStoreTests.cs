using Plex.Application.Operations;
using Plex.Domain.Operations;
using Plex.Infrastructure.Operations;
using Xunit;

namespace Plex.Domain.Tests.Infrastructure;

public class InMemoryOperationStoreTests
{
    [Fact]
    public async Task AddAsync_WhenDuplicateId_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var store = new InMemoryOperationStore();
        var now = DateTimeOffset.UtcNow;
        var op = Operation.Queue("job-alpha", now);

        await store.AddAsync(op);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.AddAsync(op));
    }

    [Fact]
    public async Task ListAsync_WithStatusFilter_ShouldReturnOnlyMatchingStatus()
    {
        // Arrange
        var store = new InMemoryOperationStore();
        var now = DateTimeOffset.UtcNow;

        var op1 = Operation.Queue("job-1", now);
        var op2 = Operation.Queue("job-2", now.AddSeconds(1));
        op2.Start(now.AddSeconds(2));

        var op3 = Operation.Queue("job-3", now.AddSeconds(3));
        op3.Start(now.AddSeconds(4));
        op3.Succeed(now.AddSeconds(5));

        await store.AddAsync(op1);
        await store.AddAsync(op2);
        await store.AddAsync(op3);

        // Act
        var queuedOnly = await store.ListAsync(OperationStatus.Queued);
        var runningOnly = await store.ListAsync(OperationStatus.Running);
        var succeededOnly = await store.ListAsync(OperationStatus.Succeeded);

        // Assert
        Assert.Single(queuedOnly);
        Assert.Equal(op1.Id, queuedOnly[0].Id);

        Assert.Single(runningOnly);
        Assert.Equal(op2.Id, runningOnly[0].Id);

        Assert.Single(succeededOnly);
        Assert.Equal(op3.Id, succeededOnly[0].Id);
    }

    [Fact]
    public async Task GetStatsAsync_WhenStoreIsEmpty_ShouldReturnZeroes()
    {
        // Arrange
        var store = new InMemoryOperationStore();

        // Act
        var stats = await store.GetStatsAsync();

        // Assert
        Assert.Equal(0, stats.TotalCount);
        Assert.Equal(0, stats.QueuedCount);
        Assert.Equal(0, stats.RunningCount);
        Assert.Equal(0, stats.SucceededCount);
        Assert.Equal(0, stats.FailedCount);
        Assert.Equal(0.0, stats.SuccessRatePercentage);
    }
}
