using Bakery.Domain.Enums;

namespace Bakery.Domain.Entities;

/// <summary>
/// A durable email queue entry and its delivery log. It is saved in the same transaction as the business change that
/// triggered it, so the email survives restarts and is never queued for a change that was rolled back.
/// </summary>
public class EmailNotification
{
    private EmailNotification()
    {
    }

    public Guid Id { get; private set; }
    public int? OrderId { get; private set; }
    public string RecipientEmail { get; private set; } = string.Empty;
    public EmailRecipientType RecipientType { get; private set; }
    public EmailNotificationType NotificationType { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;

    /// <summary>Pending while queued or being retried; Failed only after the retry budget is exhausted.</summary>
    public EmailStatus Status { get; private set; }

    /// <summary>Unique per logical notification so the same email is never queued twice.</summary>
    public string DeduplicationKey { get; private set; } = string.Empty;
    public int AttemptCount { get; private set; }
    public DateTime CreatedAt { get; private set; }
    public DateTime NextAttemptAt { get; private set; }
    public DateTime? LockedUntil { get; private set; }
    public DateTime? SentAt { get; private set; }

    /// <summary>Last delivery error. Never contains credentials.</summary>
    public string? ErrorMessage { get; private set; }

    public static EmailNotification Create(
        EmailNotificationType type,
        EmailRecipientType recipientType,
        string recipientEmail,
        string subject,
        string body,
        string deduplicationKey,
        int? orderId,
        DateTime utcNow) =>
        new()
        {
            Id = Guid.NewGuid(),
            OrderId = orderId,
            NotificationType = type,
            RecipientType = recipientType,
            RecipientEmail = recipientEmail,
            Subject = subject,
            Body = body,
            DeduplicationKey = deduplicationKey,
            Status = EmailStatus.Pending,
            CreatedAt = utcNow,
            NextAttemptAt = utcNow
        };

    public void MarkSent(DateTime utcNow)
    {
        Status = EmailStatus.Sent;
        SentAt = utcNow;
        LockedUntil = null;
        ErrorMessage = null;
        AttemptCount++;

        // Reset links hold single-use secrets; do not retain them once delivered.
        if (NotificationType == EmailNotificationType.PasswordReset)
        {
            Body = string.Empty;
        }
    }

    public void MarkFailed(string error, DateTime utcNow, int maxAttempts, TimeSpan baseDelay)
    {
        AttemptCount++;
        LockedUntil = null;
        ErrorMessage = error.Length > 1000 ? error[..1000] : error;

        if (AttemptCount >= maxAttempts)
        {
            Status = EmailStatus.Failed;
            return;
        }

        // Exponential backoff: baseDelay, 2x, 4x ...
        NextAttemptAt = utcNow + TimeSpan.FromTicks(baseDelay.Ticks * (1L << Math.Min(AttemptCount - 1, 10)));
    }
}
