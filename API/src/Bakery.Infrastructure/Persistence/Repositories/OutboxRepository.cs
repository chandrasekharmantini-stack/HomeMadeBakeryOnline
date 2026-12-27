using Bakery.Application.Abstractions;
using Bakery.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Persistence.Repositories;

internal sealed class OutboxRepository : IOutboxRepository
{
    private readonly AppDbContext _db;

    public OutboxRepository(AppDbContext db) => _db = db;

    public async Task<bool> EnqueueAsync(OutboxMessage message, CancellationToken ct)
    {
        if (await _db.OutboxMessages.AnyAsync(m => m.DeduplicationKey == message.DeduplicationKey, ct))
        {
            return false;
        }

        _db.OutboxMessages.Add(message);
        return true;
    }

    public async Task<IReadOnlyList<OutboxMessage>> ClaimDueAsync(int batchSize, DateTime utcNow, TimeSpan lockDuration, CancellationToken ct)
    {
        var candidateIds = await _db.OutboxMessages
            .Where(m => m.ProcessedAt == null && m.FailedAt == null && m.NextAttemptAt <= utcNow
                        && (m.LockedUntil == null || m.LockedUntil < utcNow))
            .OrderBy(m => m.NextAttemptAt)
            .Select(m => m.Id)
            .Take(batchSize)
            .ToListAsync(ct);

        var claimed = new List<Guid>();
        var lockUntil = utcNow + lockDuration;
        foreach (var id in candidateIds)
        {
            // Compare-and-set: only one worker can move the lock for a message.
            var rows = await _db.OutboxMessages
                .Where(m => m.Id == id && m.ProcessedAt == null && (m.LockedUntil == null || m.LockedUntil < utcNow))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.LockedUntil, (DateTime?)lockUntil), ct);
            if (rows == 1) claimed.Add(id);
        }

        if (claimed.Count == 0) return Array.Empty<OutboxMessage>();

        return await _db.OutboxMessages.Where(m => claimed.Contains(m.Id)).OrderBy(m => m.NextAttemptAt).ToListAsync(ct);
    }

    public Task SaveAsync(OutboxMessage message, CancellationToken ct) => _db.SaveChangesAsync(ct);
}
