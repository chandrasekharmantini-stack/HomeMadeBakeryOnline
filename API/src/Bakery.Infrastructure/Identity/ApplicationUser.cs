using Microsoft.AspNetCore.Identity;

namespace Bakery.Infrastructure.Identity;

public class ApplicationUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;

    /// <summary>Set on the seeded Admin so the initial password must be replaced before admin APIs unlock.</summary>
    public bool MustChangePassword { get; set; }
    public DateTime CreatedAt { get; set; }
}
