using System.Net;
using Bakery.Application.Dtos;
using Bakery.Domain.Enums;
using Bakery.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Tests.Integration;

public class ContactTests
{
    [Fact]
    public async Task ValidEnquiry_IsQueuedForTheActiveAdmin()
    {
        using var factory = new BakeryApiFactory();
        var response = await factory.CreateClient().PostJsonAsync("/api/contact/enquiries",
            new CustomerEnquiryRequest("Asha Customer", "asha@example.com", "9876543210", "Can you make a custom chocolate cake?"));

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.Equal("Your enquiry has been sent.", (await response.ReadAsync<MessageResponse>())!.Message);

        var notification = await factory.WithDbAsync(db => db.EmailNotifications
            .SingleAsync(e => e.NotificationType == EmailNotificationType.CustomerEnquiryAdminNotification));
        Assert.Equal(BakeryApiFactory.AdminEmail, notification.RecipientEmail);
        Assert.Equal(EmailRecipientType.Admin, notification.RecipientType);
        Assert.Contains("Asha Customer", notification.Body);
        Assert.Contains("Can you make a custom chocolate cake?", notification.Body);

        await factory.DispatchOutboxAsync();
        Assert.Contains(factory.Email.Sent, email =>
            email.To == BakeryApiFactory.AdminEmail && email.Subject == "New customer enquiry");
    }
}
