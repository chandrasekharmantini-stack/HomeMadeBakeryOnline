using Bakery.Application.Abstractions;
using Bakery.Domain.Entities;
using Bakery.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bakery.Infrastructure.Identity;

internal sealed class TokenRevocationService : ITokenRevocationService
{
    private readonly AppDbContext _db;
    private readonly TimeProvider _clock;

    public TokenRevocationService(AppDbContext db, TimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task RevokeAsync(string tokenId, DateTime expiresAtUtc, CancellationToken ct)
    {
        if (await _db.RevokedTokens.AnyAsync(t => t.TokenId == tokenId, ct)) return;

        _db.RevokedTokens.Add(new RevokedToken { TokenId = tokenId, ExpiresAt = expiresAtUtc });
        await _db.SaveChangesAsync(ct);

        // Expired JWTs are rejected on their own, so their revocation rows can be dropped.
        var now = _clock.GetUtcNow().UtcDateTime;
        await _db.RevokedTokens.Where(t => t.ExpiresAt < now).ExecuteDeleteAsync(ct);
    }

    public Task<bool> IsRevokedAsync(string tokenId, CancellationToken ct) =>
        _db.RevokedTokens.AnyAsync(t => t.TokenId == tokenId, ct);
}
