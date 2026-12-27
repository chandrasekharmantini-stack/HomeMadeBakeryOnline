using Bakery.Domain.Enums;

namespace Bakery.Domain.Entities;

/// <summary>Email queued in the same transaction as the business change that triggered it.</summary>
public class OutboxMessage
{
    private OutboxMessage()
    {
    }

    public Guid Id { get; private set; }
    public OutboxMessageType Type { get; private set; }
    public string Recipient { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;

    /// <summary>Unique per logical notification so the same email is never queued twice.</summary>
    public string DeduplicationKey { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public DateTime? LockedUntil { get; private set; }
    public DateTime? ProcessedAt { get; private set; }
    public DateTime? FailedAt { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastError { get; private set; }

    public static OutboxMessage Create(
        OutboxMessageType type,
        string recipient,
        string subject,
        string body,
        string deduplicationKey,
        DateTime utcNow) =>
        new()
        {
            Id = Guid.NewGuid(),
            Type = type,
            Recipient = recipient,
            Subject = subject,
            Body = body,
            DeduplicationKey = deduplicationKey,
            CreatedAt = utcNow,
            NextAttemptAt = utcNow
        };

    public void MarkSent(DateTime utcNow)
    {
        ProcessedAt = utcNow;
        LockedUntil = null;
        LastError = null;
        AttemptCount++;

        // Reset links hold single-use secrets; do not retain them once delivered.
        if (Type == OutboxMessageType.PasswordReset)
        {
            Body = string.Empty;
        }
    }

    public void MarkFailed(string error, DateTime utcNow, int maxAttempts, TimeSpan baseDelay)
    {
        AttemptCount++;
        LockedUntil = null;
        LastError = error.Length > 1000 ? error[..1000] : error;

        if (AttemptCount >= maxAttempts)
        {
            FailedAt = utcNow;
            return;
        }

        // Exponential backoff: baseDelay, 2x, 4x ...
        NextAttemptAt = utcNow + TimeSpan.FromTicks(baseDelay.Ticks * (1L << Math.Min(AttemptCount - 1, 10)));
    }
}
