using Bakery.Application.Abstractions;
using Bakery.Domain.Enums;
using Bakery.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bakery.Infrastructure.Email;

/// <summary>Sends one batch of due outbox messages. Scoped so it can be driven by the worker or by tests.</summary>
public sealed class OutboxDispatcher
{
    private readonly IEmailNotificationRepository _outbox;
    private readonly IEmailService _sender;
    private readonly EmailOptions _email;
    private readonly OutboxOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(
        IEmailNotificationRepository outbox,
        IEmailService sender,
        IOptions<OutboxOptions> options,
        IOptions<EmailOptions> emailOptions,
        TimeProvider clock,
        ILogger<OutboxDispatcher> logger)
    {
        _outbox = outbox;
        _sender = sender;
        _email = emailOptions.Value;
        _options = options.Value;
        _clock = clock;
        _logger = logger;
    }

    /// <returns>Number of messages that were claimed and attempted.</returns>
    public async Task<int> ProcessBatchAsync(CancellationToken ct)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        var messages = await _outbox.ClaimDueAsync(_options.BatchSize, now, TimeSpan.FromSeconds(_options.LockSeconds), ct);

        foreach (var message in messages)
        {
            try
            {
                await _sender.SendAsync(message.RecipientEmail, message.Subject, message.Body, ct);
                message.MarkSent(_clock.GetUtcNow().UtcDateTime);
                _logger.LogInformation("Email {MessageId} ({Type}) sent", message.Id, message.NotificationType);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Only the redacted text is stored and logged; the exception object itself may embed the SMTP password.
                var error = Redact(ex.Message);
                message.MarkFailed(error, _clock.GetUtcNow().UtcDateTime, _options.MaxAttempts,
                    TimeSpan.FromSeconds(_options.BaseRetryDelaySeconds));

                if (message.Status == EmailStatus.Failed)
                {
                    _logger.LogError("Email {MessageId} ({Type}) permanently failed after {Attempts} attempts: {Error}",
                        message.Id, message.NotificationType, message.AttemptCount, error);
                }
                else
                {
                    _logger.LogWarning("Email {MessageId} ({Type}) failed (attempt {Attempts}); will retry at {NextAttempt:u}: {Error}",
                        message.Id, message.NotificationType, message.AttemptCount, message.NextAttemptAt, error);
                }
            }

            await _outbox.SaveAsync(message, ct);
        }

        return messages.Count;
    }

    // Delivery errors are stored and exposed to the admin, so make sure the SMTP password can never leak through them.
    private string Redact(string error) =>
        string.IsNullOrEmpty(_email.Password) ? error : error.Replace(_email.Password, "***", StringComparison.Ordinal);
}

internal sealed class OutboxProcessor : BackgroundService
{
    private readonly IServiceScopeFactory _scopes;
    private readonly OutboxOptions _options;
    private readonly ILogger<OutboxProcessor> _logger;

    public OutboxProcessor(IServiceScopeFactory scopes, IOptions<OutboxOptions> options, ILogger<OutboxProcessor> logger)
    {
        _scopes = scopes;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("Outbox processor disabled");
            return;
        }

        var delay = TimeSpan.FromSeconds(Math.Max(1, _options.PollIntervalSeconds));
        while (!stoppingToken.IsCancellationRequested)
        {
            var processed = 0;
            try
            {
                await using var scope = _scopes.CreateAsyncScope();
                processed = await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().ProcessBatchAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Outbox processing cycle failed");
            }

            // Keep draining while there is work; otherwise sleep.
            if (processed == 0)
            {
                try { await Task.Delay(delay, stoppingToken); }
                catch (OperationCanceledException) { break; }
            }
        }
    }
}
