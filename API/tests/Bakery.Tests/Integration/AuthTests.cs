using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Bakery.Application.Dtos;
using Bakery.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Tests.Integration;

public class AuthTests : IClassFixture<BakeryApiFactory>
{
    private readonly BakeryApiFactory _factory;

    public AuthTests(BakeryApiFactory factory) => _factory = factory;

    [Fact]
    public async Task Register_CreatesCustomer_ReturnsTokenAndProfile()
    {
        var client = _factory.CreateClient();
        var response = await client.PostJsonAsync("/api/auth/register",
            new RegisterRequest("Asha Rao", "Asha.Rao@Example.com", "+91 98765 43210", "Passw0rd!x", "Passw0rd!x"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var auth = await response.ReadAsync<AuthResponse>();
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrEmpty(auth!.AccessToken));
        Assert.Equal("asha.rao@example.com", auth.User.Email);
        Assert.Equal("9876543210", auth.User.MobileNumber);
        Assert.Equal(new[] { "Customer" }, auth.User.Roles);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var profile = await (await client.GetAsync("/api/auth/profile")).ReadAsync<ProfileDto>();
        Assert.Equal(auth.User.Id, profile!.Id);
    }

    [Fact]
    public async Task Register_CannotSelfAssignAdminRole()
    {
        var client = _factory.CreateClient();
        var payload = JsonSerializer.Serialize(new
        {
            fullName = "Sneaky",
            email = "sneaky@example.com",
            mobileNumber = "9811111111",
            password = "Passw0rd!x",
            confirmPassword = "Passw0rd!x",
            role = "Admin",
            roles = new[] { "Admin" }
        });
        var response = await client.PostAsync("/api/auth/register", new StringContent(payload, System.Text.Encoding.UTF8, "application/json"));
        var auth = await response.ReadAsync<AuthResponse>();

        Assert.Equal(new[] { "Customer" }, auth!.User.Roles);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostJsonAsync("/api/products", new { })).StatusCode);
    }

    [Fact]
    public async Task Register_PasswordIsHashed()
    {
        await _factory.RegisterCustomerAsync("hashcheck@example.com", "9822222222");
        var hash = await _factory.WithDbAsync(db =>
            db.Users.Where(u => u.Email == "hashcheck@example.com").Select(u => u.PasswordHash).SingleAsync());

        Assert.NotNull(hash);
        Assert.DoesNotContain("Passw0rd!x", hash);
    }

    [Fact]
    public async Task Register_DuplicateEmail_Returns409()
    {
        await _factory.RegisterCustomerAsync("dup@example.com", "9833333331");
        var response = await _factory.CreateClient().PostJsonAsync("/api/auth/register",
            new RegisterRequest("Other", "DUP@example.com", "9833333332", "Passw0rd!x", "Passw0rd!x"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Register_DuplicateMobile_EvenWithDifferentFormat_Returns409()
    {
        await _factory.RegisterCustomerAsync("m1@example.com", "9844444444");
        var response = await _factory.CreateClient().PostJsonAsync("/api/auth/register",
            new RegisterRequest("Other", "m2@example.com", "+919844444444", "Passw0rd!x", "Passw0rd!x"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", "9876543210", "Passw0rd!x", "Passw0rd!x", "email")]
    [InlineData("v1@example.com", "1234567890", "Passw0rd!x", "Passw0rd!x", "mobileNumber")]
    [InlineData("v2@example.com", "98765", "Passw0rd!x", "Passw0rd!x", "mobileNumber")]
    [InlineData("v3@example.com", "9876543210", "weak", "weak", "password")]
    [InlineData("v4@example.com", "9876543210", "Passw0rd!x", "Different1!", "confirmPassword")]
    public async Task Register_InvalidInput_Returns400WithFieldError(string email, string mobile, string password, string confirm, string field)
    {
        var response = await _factory.CreateClient().PostJsonAsync("/api/auth/register",
            new RegisterRequest("Test User", email, mobile, password, confirm));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.ReadAsync<ValidationProblemDetails>();
        Assert.Contains(field, problem!.Errors.Keys);
    }

    [Fact]
    public async Task Login_Succeeds_WithCorrectCredentials_AndFailsWithWrongPassword()
    {
        await _factory.RegisterCustomerAsync("login@example.com", "9855555555");
        var client = _factory.CreateClient();

        var ok = await client.PostJsonAsync("/api/auth/login", new LoginRequest("login@example.com", "Passw0rd!x"));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);

        var bad = await client.PostJsonAsync("/api/auth/login", new LoginRequest("login@example.com", "Wrong-pass1!"));
        Assert.Equal(HttpStatusCode.Unauthorized, bad.StatusCode);

        var unknown = await client.PostJsonAsync("/api/auth/login", new LoginRequest("nobody@example.com", "Passw0rd!x"));
        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
    }

    [Fact]
    public async Task Login_LocksAccountAfterRepeatedFailures()
    {
        await _factory.RegisterCustomerAsync("lock@example.com", "9866666666");
        var client = _factory.CreateClient();

        for (var i = 0; i < 5; i++)
        {
            await client.PostJsonAsync("/api/auth/login", new LoginRequest("lock@example.com", "Wrong-pass1!"));
        }

        var response = await client.PostJsonAsync("/api/auth/login", new LoginRequest("lock@example.com", "Passw0rd!x"));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task SeededAdmin_CanLogin_AndHasAdminRole()
    {
        var admin = await _factory.CreateAdminClientAsync();
        var profile = await (await admin.GetAsync("/api/auth/profile")).ReadAsync<ProfileDto>();

        Assert.Equal(new[] { "Admin" }, profile!.Roles);
    }

    [Fact]
    public async Task Profile_WithoutToken_Returns401_AndWithGarbageToken_Returns401()
    {
        var client = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/profile")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "abc.def.ghi");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/profile")).StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesToken()
    {
        var (client, _) = await _factory.RegisterCustomerAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/profile")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/logout", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/profile")).StatusCode);
    }

    [Fact]
    public async Task ForgotAndResetPassword_FullFlow_InvalidatesOldPasswordAndTokens()
    {
        var (oldClient, _) = await _factory.RegisterCustomerAsync("reset@example.com", "9877777777");
        var anon = _factory.CreateClient();

        var forgot = await anon.PostJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest("reset@example.com"));
        Assert.Equal(HttpStatusCode.OK, forgot.StatusCode);
        await _factory.DispatchOutboxAsync();

        var mail = Assert.Single(_factory.Email.Sent, m => m.To == "reset@example.com" && m.Subject.Contains("reset your password"));
        var match = Regex.Match(mail.Body, "token=([^\"&]+)");
        Assert.True(match.Success);
        var token = Uri.UnescapeDataString(match.Groups[1].Value);

        var reset = await anon.PostJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest("reset@example.com", token, "N3w!Passw0rd", "N3w!Passw0rd"));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anon.PostJsonAsync("/api/auth/login", new LoginRequest("reset@example.com", "Passw0rd!x"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await anon.PostJsonAsync("/api/auth/login", new LoginRequest("reset@example.com", "N3w!Passw0rd"))).StatusCode);

        // JWT issued before the reset is no longer accepted.
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldClient.GetAsync("/api/auth/profile")).StatusCode);

        // Token is single use.
        var again = await anon.PostJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest("reset@example.com", token, "An0ther!Pass", "An0ther!Pass"));
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [Fact]
    public async Task ForgotPassword_UnknownEmail_LooksIdentical_AndSendsNothing()
    {
        var before = _factory.Email.Sent.Count;
        var response = await _factory.CreateClient().PostJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest("ghost@example.com"));
        await _factory.DispatchOutboxAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain(_factory.Email.Sent.Skip(before), m => m.To == "ghost@example.com");
    }

    [Fact]
    public async Task ResetPassword_WithBadToken_Returns400()
    {
        await _factory.RegisterCustomerAsync("badtoken@example.com", "9888888888");
        var response = await _factory.CreateClient().PostJsonAsync("/api/auth/reset-password",
            new ResetPasswordRequest("badtoken@example.com", "not-a-real-token", "N3w!Passw0rd", "N3w!Passw0rd"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
