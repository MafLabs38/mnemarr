using System.Security.Claims;
using System.Text.Json.Serialization;
using Mnemarr.Api.V1.Security;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Audit;

namespace Mnemarr.Api.V1.Accounts;

public sealed record AccountResource(Guid Id, string Name, string Kind, string Role, bool Enabled, DateTimeOffset CreatedAt, AccountIdentityResource? Identity = null)
{
    public static AccountResource From(Account account, AccountIdentity? identity = null, bool current = true) =>
        new(account.Id, account.Name, account.Kind.ToString(), account.Role, account.Enabled, account.CreatedAt, identity is null ? null : AccountIdentityResource.From(identity, current));
}

/// <summary>Who a person is at the identity provider of the MCP endpoint (ADR 0051): the issuer and the subject of the tokens an assistant of claude.ai presents, and since when.</summary>
public sealed record AccountIdentityResource(string Issuer, string Subject, DateTimeOffset LinkedAt, bool Current)
{
    /// <summary><paramref name="current"/>: the link was made at the identity provider that is configured now (otherwise it opens nothing, and the page says to link again).</summary>
    public static AccountIdentityResource From(AccountIdentity identity, bool current = true) => new(identity.Issuer, identity.Subject, identity.LinkedAt, current);
}

public sealed record LinkIdentityRequest(string Subject);

public sealed record RoleResource(string Name, string Description, IReadOnlyList<string> Permissions, bool ForUsers, bool ForServices)
{
    public static RoleResource From(Role role) =>
        new(role.Name, role.Description, [.. role.Permissions.Order(StringComparer.Ordinal)], role.ForUsers, role.ForServices);
}

public sealed record ApiKeyResource(
    Guid Id, string Name, string Prefix, IReadOnlyList<Guid>? Sources, DateTimeOffset CreatedAt, DateTimeOffset? ExpiresAt, DateTimeOffset? LastUsedAt, DateTimeOffset? RevokedAt)
{
    public static ApiKeyResource From(ApiKey key) =>
        new(key.Id, key.Name, key.Prefix, key.Sources, key.CreatedAt, key.ExpiresAt, key.LastUsedAt, key.RevokedAt);
}

/// <summary>A key that has just been created: the secret is in this answer and nowhere else, ever.</summary>
public sealed record CreatedApiKeyResource(ApiKeyResource Key, string Secret);

public sealed record SessionResource(Guid AccountId, string Name, string Kind, string Role, IReadOnlyList<string> Permissions)
{
    /// <summary>The session of whoever is signed in, from their claims: the one way it is built, at sign-in and on every read.</summary>
    public static SessionResource From(ClaimsPrincipal user) => new(
        user.AccountId() ?? Guid.Empty,
        user.Identity?.Name ?? string.Empty,
        user.FindFirstValue(MnemarrClaims.Kind) ?? string.Empty,
        user.FindFirstValue(ClaimTypes.Role) ?? string.Empty,
        [.. user.FindAll(MnemarrClaims.Permission).Select(claim => claim.Value).Order(StringComparer.Ordinal)]);
}

public sealed record LoginRequest(string Name, string Password);

public sealed record ChangeOwnPasswordRequest(string CurrentPassword, string NewPassword);

public sealed record CreateAccountRequest(string Name, string Kind, string Role, string? Password);

public sealed record UpdateAccountRequest(string Role, [property: JsonRequired] bool Enabled);

public sealed record SetPasswordRequest(string Password);

public sealed record CreateApiKeyRequest(string Name, IReadOnlyList<Guid>? Sources, DateTimeOffset? ExpiresAt);
