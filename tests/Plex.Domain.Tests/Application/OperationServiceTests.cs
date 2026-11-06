using Plex.Application.Operations;
using Plex.Domain.Common;
using Plex.Domain.Operations;
using Plex.Infrastructure.Operations;
using Xunit;

namespace Plex.Domain.Tests.Application;

public class OperationServiceTests
{
    private sealed class CapturingEventPublisher : IOperationEventPublisher
    {
        public List<IDomainEvent> PublishedEvents { get; } = [];

        public Task PublishAsync(IDomainEvent domainEvent, CancellationToken cancellationToken = default)
        {
            PublishedEvents.Add(domainEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    [Fact]
    public async Task QueueAsync_ShouldCreateQueuedOperationAndPublishEvent()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var publisher = new CapturingEventPublisher();
        var store = new InMemoryOperationStore();
        var service = new OperationService(store, timeProvider, publisher);

        // Act
        var operation = await service.QueueAsync("batch-data-sync");

        // Assert
        Assert.NotEqual(Guid.Empty, operation.Id);
        Assert.Equal("batch-data-sync", operation.Name);
        Assert.Equal(OperationStatus.Queued, operation.Status);
        Assert.Equal(now, operation.CreatedAt);

        var stored = await store.GetAsync(operation.Id);
        Assert.NotNull(stored);
        Assert.Equal(operation.Id, stored.Id);

        Assert.Single(publisher.PublishedEvents);
        var queuedEvent = Assert.IsType<OperationQueuedDomainEvent>(publisher.PublishedEvents.First());
        Assert.Equal(operation.Id, queuedEvent.OperationId);
        Assert.Equal("batch-data-sync", queuedEvent.Name);
        Assert.Equal(now, queuedEvent.OccurredAt);
        Assert.Empty(operation.DomainEvents);
    }

    [Fact]
    public async Task StartAsync_ShouldTransitionToRunningAndPublishEvent()
    {
        // Arrange
        var createdTime = new DateTimeOffset(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
        var startTime = createdTime.AddMinutes(1);
        var timeProvider = new FixedTimeProvider(startTime);
        var publisher = new CapturingEventPublisher();
        var store = new InMemoryOperationStore();
        var service = new OperationService(store, timeProvider, publisher);

        var operation = await service.QueueAsync("reconciliation");
        publisher.PublishedEvents.Clear();

        // Act
        var running = await service.StartAsync(operation.Id);

        // Assert
        Assert.Equal(OperationStatus.Running, running.Status);
        Assert.Single(publisher.PublishedEvents);
        var startedEvent = Assert.IsType<OperationStartedDomainEvent>(publisher.PublishedEvents.First());
        Assert.Equal(operation.Id, startedEvent.OperationId);
        Assert.Equal(startTime, startedEvent.OccurredAt);
    }

    [Fact]
    public async Task SucceedAsync_ShouldTransitionToSucceededAndPublishEvent()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var publisher = new CapturingEventPublisher();
        var store = new InMemoryOperationStore();
        var service = new OperationService(store, timeProvider, publisher);

        var operation = await service.QueueAsync("reconciliation");
        await service.StartAsync(operation.Id);
        publisher.PublishedEvents.Clear();

        // Act
        var succeeded = await service.SucceedAsync(operation.Id);

        // Assert
        Assert.Equal(OperationStatus.Succeeded, succeeded.Status);
        Assert.Single(publisher.PublishedEvents);
        var succeededEvent = Assert.IsType<OperationSucceededDomainEvent>(publisher.PublishedEvents.First());
        Assert.Equal(operation.Id, succeededEvent.OperationId);
        Assert.Equal(now, succeededEvent.OccurredAt);
    }

    [Fact]
    public async Task FailAsync_ShouldTransitionToFailedAndPublishEvent()
    {
        // Arrange
        var now = new DateTimeOffset(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var publisher = new CapturingEventPublisher();
        var store = new InMemoryOperationStore();
        var service = new OperationService(store, timeProvider, publisher);

        var operation = await service.QueueAsync("reconciliation");
        await service.StartAsync(operation.Id);
        publisher.PublishedEvents.Clear();

        // Act
        var failed = await service.FailAsync(operation.Id, "Timeout during processing");

        // Assert
        Assert.Equal(OperationStatus.Failed, failed.Status);
        Assert.Single(publisher.PublishedEvents);
        var failedEvent = Assert.IsType<OperationFailedDomainEvent>(publisher.PublishedEvents.First());
        Assert.Equal(operation.Id, failedEvent.OperationId);
        Assert.Equal("Timeout during processing", failedEvent.Reason);
        Assert.Equal(now, failedEvent.OccurredAt);
    }

    [Fact]
    public async Task StartAsync_WhenNotFound_ShouldThrowKeyNotFoundException()
    {
        // Arrange
        var service = new OperationService(new InMemoryOperationStore(), TimeProvider.System);

        // Act & Assert
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.StartAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task StartAsync_WhenAlreadyRunning_ShouldThrowInvalidOperationException()
    {
        // Arrange
        var service = new OperationService(new InMemoryOperationStore(), TimeProvider.System);
        var operation = await service.QueueAsync("test-job");
        await service.StartAsync(operation.Id);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.StartAsync(operation.Id));
    }

    [Fact]
    public async Task GetStatsAsync_ShouldReturnAggregatedMetrics()
    {
        // Arrange
        var store = new InMemoryOperationStore();
        var service = new OperationService(store, TimeProvider.System);

        var op1 = await service.QueueAsync("job-1");
        var op2 = await service.QueueAsync("job-2");
        var op3 = await service.QueueAsync("job-3");

        await service.StartAsync(op2.Id);
        await service.SucceedAsync(op2.Id);

        await service.StartAsync(op3.Id);
        await service.FailAsync(op3.Id, "Database unreachable");

        // Act
        var stats = await service.GetStatsAsync();

        // Assert
        Assert.Equal(3, stats.TotalCount);
        Assert.Equal(1, stats.QueuedCount);
        Assert.Equal(0, stats.RunningCount);
        Assert.Equal(1, stats.SucceededCount);
        Assert.Equal(1, stats.FailedCount);
        Assert.Equal(33.33, stats.SuccessRatePercentage);
    }
}
