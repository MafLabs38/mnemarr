using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Mnemarr.Core.Audit;
using Mnemarr.Core.Configuration;
using Mnemarr.Core.Storage;

namespace Mnemarr.Core.Accounts;

/// <summary>The identity that an account is linked to at an identity provider (ADR 0051): who it is there (the issuer and the subject of its tokens), and since when.</summary>
public sealed record AccountIdentity(string Issuer, string Subject, DateTimeOffset LinkedAt);

public interface IAccountIdentityStore
{
    /// <summary>Links an account to an identity, replacing the one it had.</summary>
    void Link(Guid accountId, AccountIdentity identity);

    bool Unlink(Guid accountId);

    AccountIdentity? Get(Guid accountId);

    /// <summary>The account linked to an identity.</summary>
    Guid? Find(string issuer, string subject);

    /// <summary>Every link, by account.</summary>
    IReadOnlyDictionary<Guid, AccountIdentity> All();
}

public sealed class SqliteAccountIdentityStore : IAccountIdentityStore
{
    private const int UniqueViolation = 2067;
    private readonly IDatabase _database;

    public SqliteAccountIdentityStore(IDatabase database)
    {
        _database = database;
    }

    public void Link(Guid accountId, AccountIdentity identity)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO account_identities (account_id, issuer, subject, linked_at) VALUES ($account, $issuer, $subject, $at) ON CONFLICT(account_id) DO UPDATE SET issuer = $issuer, subject = $subject, linked_at = $at";
        command.Parameters.AddWithValue("$account", accountId.ToString());
        command.Parameters.AddWithValue("$issuer", identity.Issuer);
        command.Parameters.AddWithValue("$subject", identity.Subject);
        command.Parameters.AddWithValue("$at", StorageText.Format(identity.LinkedAt));
        try
        {
            command.ExecuteNonQuery();
        }
        catch (SqliteException ex) when (ex.SqliteExtendedErrorCode == UniqueViolation)
        {
            throw new RejectedException(Problem.Conflict, "Another account is linked to that identity already.");
        }
    }

    public bool Unlink(Guid accountId)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM account_identities WHERE account_id = $account";
        command.Parameters.AddWithValue("$account", accountId.ToString());
        return command.ExecuteNonQuery() > 0;
    }

    public AccountIdentity? Get(Guid accountId)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT issuer, subject, linked_at FROM account_identities WHERE account_id = $account";
        command.Parameters.AddWithValue("$account", accountId.ToString());
        using var reader = command.ExecuteReader();
        return reader.Read() ? Read(reader) : null;
    }

    public Guid? Find(string issuer, string subject)
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT account_id FROM account_identities WHERE issuer = $issuer AND subject = $subject";
        command.Parameters.AddWithValue("$issuer", issuer);
        command.Parameters.AddWithValue("$subject", subject);
        return command.ExecuteScalar() is string id ? Guid.Parse(id) : null;
    }

    public IReadOnlyDictionary<Guid, AccountIdentity> All()
    {
        using var connection = _database.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT issuer, subject, linked_at, account_id FROM account_identities";
        using var reader = command.ExecuteReader();
        var all = new Dictionary<Guid, AccountIdentity>();
        while (reader.Read())
        {
            all[Guid.Parse(reader.GetString(3))] = Read(reader);
        }

        return all;
    }

    private static AccountIdentity Read(SqliteDataReader reader) => new(reader.GetString(0), reader.GetString(1), DateTimeOffset.Parse(reader.GetString(2), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
}

/// <summary>
/// The link between a person's account and who they are at the identity provider of the MCP endpoint (ADR 0051): an administrator links an account to the subject of the tokens, and a token with a linked subject acts as that
/// account, with its role as it is now (a disabled account is refused). Only a person's account can be linked, never a service account or an account of Mnemarr itself: those have keys. What is linked and unlinked is audited.
/// </summary>
public sealed class AccountIdentityService
{
    public const int MaxSubjectLength = 200;

    private readonly IAccountStore _accounts;
    private readonly IAccountIdentityStore _identities;
    private readonly IAuditLog _audit;
    private readonly IOptionsMonitor<McpOAuthOptions> _oauth;
    private readonly TimeProvider _clock;

    public AccountIdentityService(IAccountStore accounts, IAccountIdentityStore identities, IAuditLog audit, IOptionsMonitor<McpOAuthOptions> oauth, TimeProvider clock)
    {
        _accounts = accounts;
        _identities = identities;
        _audit = audit;
        _oauth = oauth;
        _clock = clock;
    }

    public AccountIdentity? Get(Guid accountId) => _identities.Get(accountId);

    /// <summary>
    /// Whether a link was made at the identity provider that is configured now: one made at another no longer opens anything, and the page says so. With OAuth off there is no provider to compare with, and nothing is said
    /// of the links that were made (they work again when it is turned back on).
    /// </summary>
    public bool IsCurrent(AccountIdentity identity) => _oauth.CurrentValue.Issuer is not { } issuer || string.Equals(identity.Issuer, issuer, StringComparison.Ordinal);

    public IReadOnlyDictionary<Guid, AccountIdentity> All() => _identities.All();

    /// <summary>Links an account to the subject of the tokens of the configured identity provider.</summary>
    public AccountIdentity Link(Guid accountId, string subject, string actor)
    {
        var issuer = _oauth.CurrentValue.Issuer ?? throw new RejectedException(Problem.Conflict, "OAuth is off on this Mnemarr: set MNEMARR__MCP__OAUTH__AUTHORITY and MNEMARR__MCP__OAUTH__RESOURCE first.");
        var account = _accounts.Existing(accountId);
        if (account.Kind != AccountKind.User || account.IsSystem)
        {
            throw new RejectedException(Problem.Invalid, "Only the account of a person can be linked to an identity: a service account has keys.");
        }

        var cleaned = subject.Trim();
        if (cleaned.Length is 0 or > MaxSubjectLength || cleaned.Any(character => char.IsWhiteSpace(character) || char.IsControl(character)))
        {
            throw new RejectedException(Problem.Invalid, $"The subject is the text the identity provider gives a person (at most {MaxSubjectLength} characters, no space).");
        }

        var identity = new AccountIdentity(issuer, cleaned, _clock.GetUtcNow());
        _identities.Link(accountId, identity);
        _audit.Append(actor, "account.identity-linked", account.Name, cleaned);
        return identity;
    }

    public void Unlink(Guid accountId, string actor)
    {
        var account = _accounts.Existing(accountId);
        if (_identities.Unlink(accountId))
        {
            _audit.Append(actor, "account.identity-unlinked", account.Name);
        }
    }

    /// <summary>
    /// Who a token is, once the identity provider vouched for it: the account linked to its subject, as it is now. Null when no account is linked, or the account is disabled, is no longer a person's or was made
    /// a system account: the token is then refused, and the attempt is for the administrator to see.
    /// </summary>
    public AccessPrincipal? Resolve(string issuer, string subject)
    {
        if (_identities.Find(issuer, subject) is not { } id || _accounts.Get(id) is not { Enabled: true, Kind: AccountKind.User, IsSystem: false } account)
        {
            return null;
        }

        return new AccessPrincipal(account, account.Permissions, Sources: null, KeyId: null);
    }
}
