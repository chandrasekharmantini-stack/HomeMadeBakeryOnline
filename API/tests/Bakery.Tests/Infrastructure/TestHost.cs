using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bakery.Application.Abstractions;
using Bakery.Application.Dtos;
using Bakery.Infrastructure.Email;
using Bakery.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Bakery.Tests.Infrastructure;

public sealed record SentEmail(string To, string Subject, string Body);

/// <summary>Captures emails instead of using SMTP; can be told to fail to exercise retry handling.</summary>
public sealed class FakeEmailSender : IEmailService
{
    private readonly object _gate = new();
    private readonly List<SentEmail> _sent = new();

    public bool ShouldFail { get; set; }

    /// <summary>Error text used while <see cref="ShouldFail"/> is on.</summary>
    public string FailureMessage { get; set; } = "SMTP down (simulated)";

    public IReadOnlyList<SentEmail> Sent
    {
        get { lock (_gate) return _sent.ToList(); }
    }

    public Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken ct)
    {
        if (ShouldFail) throw new InvalidOperationException(FailureMessage);
        lock (_gate) _sent.Add(new SentEmail(toAddress, subject, htmlBody));
        return Task.CompletedTask;
    }
}

public class BakeryApiFactory : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@bakery.test";
    public const string AdminPassword = "Adm1n!Passw0rd#";
    public const string AdminNewPassword = "N3w-Adm1n#Passw0rd";
    public const string NotifyEmail = "owner-notify@bakery.test";

    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly string _uploadRoot = Path.Combine(Path.GetTempPath(), "bakery-tests-" + Guid.NewGuid().ToString("N"));

    /// <summary>The initial admin password supplied through configuration.</summary>
    protected virtual string SeedPassword => AdminPassword;

    public FakeEmailSender Email { get; } = new();
    public string UploadRoot => _uploadRoot;

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public BakeryApiFactory()
    {
        _connection.Open();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:SigningKey"] = "test-signing-key-which-is-long-enough-1234567890",
                ["Database:Initialization"] = "EnsureCreated",
                ["AdminSeed:Email"] = AdminEmail,
                ["AdminSeed:Password"] = SeedPassword,
                ["AdminSeed:MobileNumber"] = "9000000001",
                ["Notifications:AdminEmail"] = NotifyEmail,
                ["Outbox:Enabled"] = "false",
                ["Outbox:BaseRetryDelaySeconds"] = "1",
                ["RateLimiting:AuthPermitLimit"] = "100000",
                ["ImageUpload:StorageRoot"] = _uploadRoot,
                ["ImageUpload:MaxFileSizeBytes"] = "20000",
                ["Serilog:MinimumLevel:Default"] = "Warning",
                ["Swagger:Enabled"] = "true"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.AddDbContext<AppDbContext>(o => o.UseSqlite(_connection));
            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(Email);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            try { if (Directory.Exists(_uploadRoot)) Directory.Delete(_uploadRoot, true); } catch (IOException) { }
        }
    }

    /// <summary>Runs one outbox dispatch cycle (the background worker is disabled in tests).</summary>
    public async Task<int> DispatchOutboxAsync()
    {
        using var scope = Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<OutboxDispatcher>().ProcessBatchAsync(CancellationToken.None);
    }

    public async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> action)
    {
        using var scope = Services.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private int _userCounter;

    public async Task<(HttpClient Client, AuthResponse Auth)> RegisterCustomerAsync(string? email = null, string? mobile = null)
    {
        var n = Interlocked.Increment(ref _userCounter);
        email ??= $"customer{n}@example.com";
        mobile ??= $"98{n:D8}";
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new RegisterRequest($"Customer {n}", email, mobile, "Passw0rd!x", "Passw0rd!x"));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }

    /// <summary>
    /// Returns a client signed in as the admin. The seeded admin must change the initial password before admin APIs
    /// unlock, so the first call per factory performs that change; later calls log in with the new password.
    /// </summary>
    public async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, AdminNewPassword));
        if (!login.IsSuccessStatusCode)
        {
            login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, SeedPassword));
            login.EnsureSuccessStatusCode();
            var initial = (await login.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", initial.AccessToken);
            login = await client.PostAsJsonAsync("/api/auth/change-password",
                new ChangePasswordRequest(SeedPassword, AdminNewPassword, AdminNewPassword));
            login.EnsureSuccessStatusCode();
        }

        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>(Json))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }
}
public static class HttpExtensions
{
    public static Task<T?> ReadAsync<T>(this HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<T>(BakeryApiFactory.Json);

    public static Task<HttpResponseMessage> PostJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PostAsJsonAsync(url, body, BakeryApiFactory.Json);

    public static Task<HttpResponseMessage> PutJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PutAsJsonAsync(url, body, BakeryApiFactory.Json);

    public static Task<HttpResponseMessage> PatchJsonAsync<T>(this HttpClient client, string url, T body) =>
        client.PatchAsJsonAsync(url, body, BakeryApiFactory.Json);
}
