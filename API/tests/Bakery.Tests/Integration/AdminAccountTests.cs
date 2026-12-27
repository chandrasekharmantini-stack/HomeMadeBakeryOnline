using System.Net;
using System.Net.Http.Headers;
using Bakery.Application.Common;
using Bakery.Application.Dtos;
using Bakery.Infrastructure.Identity;
using Bakery.Tests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bakery.Tests.Integration;

/// <summary>Host whose admin is seeded with the weak initial password "admin", as in the real deployment.</summary>
public sealed class InitialPasswordFactory : BakeryApiFactory
{
    public const string InitialPassword = "admin";
    protected override string SeedPassword => InitialPassword;
}

public class AdminInitialPasswordTests : IClassFixture<InitialPasswordFactory>
{
    private readonly InitialPasswordFactory _factory;

    public AdminInitialPasswordTests(InitialPasswordFactory factory) => _factory = factory;

    [Fact]
    public async Task InitialPassword_WorksForLogin_ButAdminApisStayLockedUntilItIsChanged()
    {
        var client = _factory.CreateClient();
        var login = await client.PostJsonAsync("/api/auth/login",
            new LoginRequest(BakeryApiFactory.AdminEmail, InitialPasswordFactory.InitialPassword));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var initial = (await login.ReadAsync<AuthResponse>())!;
        Assert.True(initial.User.MustChangePassword);
        Assert.Equal(new[] { "Admin" }, initial.User.Roles);

        // The stored value is an Identity hash, not the plain password.
        var hash = await _factory.WithDbAsync(db => db.Users.Select(u => u.PasswordHash).FirstAsync(h => h != null));
        Assert.StartsWith("AQAAAA", hash);   // ASP.NET Core Identity v3 hash format

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", initial.AccessToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostJsonAsync("/api/products", new SaveProductRequest("X", null, 1, 10m, 1, "box", true, true, null))).StatusCode);

        // Profile and change-password remain reachable.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/profile")).StatusCode);

        var weak = await client.PostJsonAsync("/api/auth/change-password", new ChangePasswordRequest("admin", "admin2", "admin2"));
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);
        var same = await client.PostJsonAsync("/api/auth/change-password", new ChangePasswordRequest("admin", "admin", "admin"));
        Assert.Equal(HttpStatusCode.BadRequest, same.StatusCode);
        var wrongCurrent = await client.PostJsonAsync("/api/auth/change-password",
            new ChangePasswordRequest("not-it", BakeryApiFactory.AdminNewPassword, BakeryApiFactory.AdminNewPassword));
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrent.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/dashboard")).StatusCode);

        var changed = await client.PostJsonAsync("/api/auth/change-password",
            new ChangePasswordRequest("admin", BakeryApiFactory.AdminNewPassword, BakeryApiFactory.AdminNewPassword));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        var fresh = (await changed.ReadAsync<AuthResponse>())!;
        Assert.False(fresh.User.MustChangePassword);

        // The pre-change token is dead; the new one unlocks the admin APIs; the old password no longer logs in.
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/admin/dashboard")).StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", fresh.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await _factory.CreateClient().PostJsonAsync("/api/auth/login", new LoginRequest(BakeryApiFactory.AdminEmail, "admin"))).StatusCode);
    }
}

public class AdminAccountTests : IClassFixture<BakeryApiFactory>
{
    private readonly BakeryApiFactory _factory;

    public AdminAccountTests(BakeryApiFactory factory) => _factory = factory;

    [Fact]
    public async Task OnlyTwoRolesExist_AndExactlyOneAccountIsAdmin()
    {
        await _factory.CreateAdminClientAsync(); // ensures seeding has run
        var roles = await _factory.WithDbAsync(db => db.Roles.Select(r => r.Name).ToListAsync());
        Assert.Equal(new[] { "Admin", "Customer" }, roles.OrderBy(r => r).ToArray());

        var admins = await _factory.WithDbAsync(db =>
            db.UserRoles.Where(ur => db.Roles.Any(r => r.Id == ur.RoleId && r.Name == "Admin"))
                .Join(db.Users, ur => ur.UserId, u => u.Id, (ur, u) => u.Email).ToListAsync());
        Assert.Equal(BakeryApiFactory.AdminEmail, Assert.Single(admins));
    }

    [Theory]
    [InlineData("admin@bakery.test")]
    [InlineData("ADMIN@Bakery.Test")]
    public async Task AdminEmail_CannotBeRegisteredAsACustomer(string email)
    {
        var response = await _factory.CreateClient().PostJsonAsync("/api/auth/register",
            new RegisterRequest("Imposter", email, "9812345678", "Passw0rd!x", "Passw0rd!x"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task AnotherAccount_EvenIfGivenTheAdminRole_CannotUseAdminFunctionality()
    {
        const string email = "second.admin@example.com";
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var rogue = new ApplicationUser { Id = Guid.NewGuid(), UserName = email, Email = email, FullName = "Rogue", IsActive = true };
            Assert.True((await users.CreateAsync(rogue, "Passw0rd!x")).Succeeded);
            Assert.True((await users.AddToRoleAsync(rogue, Roles.Admin)).Succeeded);
        }

        var client = _factory.CreateClient();
        var login = await client.PostJsonAsync("/api/auth/login", new LoginRequest(email, "Passw0rd!x"));
        var auth = (await login.ReadAsync<AuthResponse>())!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/admin/orders")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostJsonAsync("/api/products", new SaveProductRequest("X", null, 1, 10m, 1, "box", true, true, null))).StatusCode);
    }
}
