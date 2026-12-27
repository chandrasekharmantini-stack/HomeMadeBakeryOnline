namespace Bakery.Infrastructure.Email;

public sealed class EmailOptions
{
    public const string SectionName = "Email";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;

    /// <summary>When true uses STARTTLS (587) or implicit TLS (465); when false no encryption (local dev SMTP only).</summary>
    public bool UseTls { get; set; } = true;
    public string Username { get; set; } = string.Empty;

    /// <summary>Supply via user-secrets or environment variables.</summary>
    public string Password { get; set; } = string.Empty;
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "Homemade Bakery";
}

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>Set false to disable the background dispatcher (e.g. in tests that drive it manually).</summary>
    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 10;
    public int BatchSize { get; set; } = 20;
    public int MaxAttempts { get; set; } = 6;
    public int BaseRetryDelaySeconds { get; set; } = 60;
    public int LockSeconds { get; set; } = 300;
}
