using System.Net;
using Bakery.Application.Dtos;
using Bakery.Domain.Enums;
using Bakery.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Tests.Integration;

public class AdminEmailManagementTests
{
    [Fact]
    public async Task AdminEmailIsDatabaseBacked_AndTransferRequiresAnExplicitAdminAction()
    {
        using var factory = new BakeryApiFactory();
        var admin = await factory.CreateAdminClientAsync();
        var initialSetting = await factory.WithDbAsync(db =>
            db.ApplicationSettings.SingleAsync(s => s.SettingKey == "AdminEmail"));
        Assert.Equal(BakeryApiFactory.AdminEmail, initialSetting.SettingValue);
        Assert.True(initialSetting.IsActive);

        var (customer, auth) = await factory.RegisterCustomerAsync("next-admin@example.com");
        var registration = await factory.WithDbAsync(db => db.EmailNotifications
            .SingleAsync(e => e.NotificationType == EmailNotificationType.CustomerRegisteredAdminNotification));
        Assert.Equal(BakeryApiFactory.AdminEmail, registration.RecipientEmail);
        Assert.Equal(EmailRecipientType.Admin, registration.RecipientType);
        Assert.Contains(auth.User.Email, registration.Body);

        var missingCustomer = await admin.PutJsonAsync(
            "/api/admin/settings/admin-email", new UpdateAdminEmailRequest("missing@example.com"));
        Assert.Equal(HttpStatusCode.Conflict, missingCustomer.StatusCode);

        var changed = await admin.PutJsonAsync(
            "/api/admin/settings/admin-email", new UpdateAdminEmailRequest(auth.User.Email));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        Assert.Equal(auth.User.Email, (await changed.ReadAsync<AdminEmailDto>())!.Email);

        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync("/api/admin/dashboard")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.GetAsync("/api/admin/dashboard")).StatusCode);

        var login = await factory.CreateClient().PostJsonAsync(
            "/api/auth/login", new LoginRequest(auth.User.Email, "Passw0rd!x"));
        var newAdmin = (await login.ReadAsync<AuthResponse>())!;
        Assert.Contains("Admin", newAdmin.User.Roles);
        var newAdminClient = factory.CreateClient();
        newAdminClient.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", newAdmin.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await newAdminClient.GetAsync("/api/admin/dashboard")).StatusCode);

        var activeAdmins = await factory.WithDbAsync(db =>
            db.Users.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id &&
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == "Admin")))
                .Select(u => u.Email).ToListAsync());
        Assert.Equal(auth.User.Email, Assert.Single(activeAdmins));

        var setting = await factory.WithDbAsync(db =>
            db.ApplicationSettings.SingleAsync(s => s.SettingKey == "AdminEmail"));
        Assert.Equal(auth.User.Email, setting.SettingValue);
        Assert.True(setting.UpdatedDate >= setting.CreatedDate);
    }
}
