using System.Collections.Concurrent;
using Plex.Application.Operations;
using Plex.Domain.Operations;

namespace Plex.Infrastructure.Operations;

public sealed class InMemoryOperationStore : IOperationStore
{
    private readonly ConcurrentDictionary<Guid, Operation> _operations = new();

    public Task AddAsync(Operation operation, CancellationToken cancellationToken = default)
    {
        if (!_operations.TryAdd(operation.Id, operation))
            throw new InvalidOperationException($"Operation {operation.Id} already exists.");

        return Task.CompletedTask;
    }

    public Task<Operation?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        _operations.TryGetValue(id, out var operation);
        return Task.FromResult(operation);
    }

    public Task<IReadOnlyList<Operation>> ListAsync(
        OperationStatus? status = null,
        int take = 50,
        CancellationToken cancellationToken = default)
    {
        var query = _operations.Values.AsEnumerable();

        if (status.HasValue)
        {
            query = query.Where(o => o.Status == status.Value);
        }

        var list = query
            .OrderByDescending(o => o.CreatedAt)
            .Take(Math.Clamp(take, 1, 100))
            .ToList();

        return Task.FromResult<IReadOnlyList<Operation>>(list);
    }

    public Task SaveAsync(Operation operation, CancellationToken cancellationToken = default)
    {
        _operations[operation.Id] = operation;
        return Task.CompletedTask;
    }

    public Task<OperationStats> GetStatsAsync(CancellationToken cancellationToken = default)
    {
        var values = _operations.Values.ToList();
        var total = values.Count;
        var queued = values.Count(o => o.Status == OperationStatus.Queued);
        var running = values.Count(o => o.Status == OperationStatus.Running);
        var succeeded = values.Count(o => o.Status == OperationStatus.Succeeded);
        var failed = values.Count(o => o.Status == OperationStatus.Failed);

        var successRate = total == 0 ? 0.0 : Math.Round((double)succeeded / total * 100, 2);

        return Task.FromResult(new OperationStats(total, queued, running, succeeded, failed, successRate));
    }
}
