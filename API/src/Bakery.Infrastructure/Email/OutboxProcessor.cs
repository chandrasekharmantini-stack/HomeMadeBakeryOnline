using Bakery.Application.Abstractions;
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
    private readonly IOutboxRepository _outbox;
    private readonly IEmailSender _sender;
    private readonly OutboxOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<OutboxDispatcher> _logger;

    public OutboxDispatcher(
        IOutboxRepository outbox,
        IEmailSender sender,
        IOptions<OutboxOptions> options,
        TimeProvider clock,
        ILogger<OutboxDispatcher> logger)
    {
        _outbox = outbox;
        _sender = sender;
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
                await _sender.SendAsync(message.Recipient, message.Subject, message.Body, ct);
                message.MarkSent(_clock.GetUtcNow().UtcDateTime);
                _logger.LogInformation("Email {MessageId} ({Type}) sent", message.Id, message.Type);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                message.MarkFailed(ex.Message, _clock.GetUtcNow().UtcDateTime, _options.MaxAttempts,
                    TimeSpan.FromSeconds(_options.BaseRetryDelaySeconds));

                if (message.FailedAt is not null)
                {
                    _logger.LogError(ex, "Email {MessageId} ({Type}) permanently failed after {Attempts} attempts",
                        message.Id, message.Type, message.AttemptCount);
                }
                else
                {
                    _logger.LogWarning(ex, "Email {MessageId} ({Type}) failed (attempt {Attempts}); will retry at {NextAttempt:u}",
                        message.Id, message.Type, message.AttemptCount, message.NextAttemptAt);
                }
            }

            await _outbox.SaveAsync(message, ct);
        }

        return messages.Count;
    }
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
