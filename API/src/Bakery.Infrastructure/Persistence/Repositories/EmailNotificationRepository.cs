using Bakery.Application.Abstractions;
using Bakery.Application.Common;
using Bakery.Domain.Entities;
using Bakery.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Persistence.Repositories;

internal sealed class EmailNotificationRepository : IEmailNotificationRepository
{
    private readonly AppDbContext _db;

    public EmailNotificationRepository(AppDbContext db) => _db = db;

    public async Task<bool> EnqueueAsync(EmailNotification message, CancellationToken ct)
    {
        // Also check what is queued in this unit of work but not saved yet.
        if (_db.EmailNotifications.Local.Any(m => m.DeduplicationKey == message.DeduplicationKey) ||
            await _db.EmailNotifications.AnyAsync(m => m.DeduplicationKey == message.DeduplicationKey, ct))
        {
            return false;
        }

        _db.EmailNotifications.Add(message);
        return true;
    }

    public async Task<IReadOnlyList<EmailNotification>> ClaimDueAsync(int batchSize, DateTime utcNow, TimeSpan lockDuration, CancellationToken ct)
    {
        var candidateIds = await _db.EmailNotifications
            .Where(m => m.Status == EmailStatus.Pending && m.NextAttemptAt <= utcNow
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
            var rows = await _db.EmailNotifications
                .Where(m => m.Id == id && m.Status == EmailStatus.Pending && (m.LockedUntil == null || m.LockedUntil < utcNow))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.LockedUntil, (DateTime?)lockUntil), ct);
            if (rows == 1) claimed.Add(id);
        }

        if (claimed.Count == 0) return Array.Empty<EmailNotification>();

        return await _db.EmailNotifications.Where(m => claimed.Contains(m.Id)).OrderBy(m => m.NextAttemptAt).ToListAsync(ct);
    }

    public Task SaveAsync(EmailNotification message, CancellationToken ct) => _db.SaveChangesAsync(ct);

    public async Task<PagedResult<EmailNotification>> ListAsync(EmailNotificationQuery query, CancellationToken ct)
    {
        var source = _db.EmailNotifications.AsNoTracking().AsQueryable();
        if (query.OrderId.HasValue) source = source.Where(m => m.OrderId == query.OrderId.Value);
        if (query.Status.HasValue) source = source.Where(m => m.Status == query.Status.Value);

        var total = await source.CountAsync(ct);
        var items = await source
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .ToListAsync(ct);
        return new PagedResult<EmailNotification>(items, query.Page, query.PageSize, total);
    }
}
