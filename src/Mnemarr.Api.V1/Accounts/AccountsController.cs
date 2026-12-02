using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Mnemarr.Api.V1.Security;
using Mnemarr.Core.Accounts;

namespace Mnemarr.Api.V1.Accounts;

/// <summary>The accounts and the roles: what an administrator manages.</summary>
[ApiController]
[Route("api/v1")]
[Authorize(Policy = Permissions.AccountsManage)]
public sealed class AccountsController : ControllerBase
{
    private readonly IAccountStore _store;
    private readonly AccountService _accounts;
    private readonly AccountIdentityService _identities;

    public AccountsController(IAccountStore store, AccountService accounts, AccountIdentityService identities)
    {
        _store = store;
        _accounts = accounts;
        _identities = identities;
    }

    private string Actor => User.ActorName();

    [HttpGet("roles")]
    public IReadOnlyList<RoleResource> GetRoles() => [.. Roles.All.Where(role => !role.System).Select(RoleResource.From)];

    [HttpGet("accounts")]
    public IReadOnlyList<AccountResource> GetAccounts()
    {
        var identities = _identities.All();
        return [.. _store.List().Where(account => !account.IsSystem).Select(account => Resource(account, identities.GetValueOrDefault(account.Id)))];
    }

    [HttpGet("accounts/{id:guid}")]
    [ProducesResponseType<AccountResource>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult<AccountResource> GetAccount(Guid id) =>
        _store.Get(id) is { IsSystem: false } account ? Resource(account, _identities.Get(id)) : NotFound();

    /// <summary>An account with the identity it is linked to, and whether that link was made at the identity provider that is configured now.</summary>
    private AccountResource Resource(Account account, AccountIdentity? identity) => AccountResource.From(account, identity, identity is null || _identities.IsCurrent(identity));

    [HttpPost("accounts")]
    [ProducesResponseType<AccountResource>(StatusCodes.Status201Created)]
    public ActionResult<AccountResource> CreateAccount(CreateAccountRequest request)
    {
        if (!Enum.TryParse<AccountKind>(request.Kind, ignoreCase: false, out var kind) || !Enum.IsDefined(kind))
        {
            return Problem(statusCode: StatusCodes.Status400BadRequest, title: "The kind of an account is User or Service.");
        }

        var account = _accounts.Create(request.Name, kind, request.Role, request.Password, Actor);
        return CreatedAtAction(nameof(GetAccount), new { id = account.Id }, Resource(account, null));
    }

    [HttpPut("accounts/{id:guid}")]
    public ActionResult<AccountResource> UpdateAccount(Guid id, UpdateAccountRequest request) =>
        Resource(_accounts.Update(id, request.Role, request.Enabled, Actor), _identities.Get(id));

    /// <summary>Links a person's account to the subject of the tokens of the identity provider of the MCP endpoint: a token with that subject then acts as the account (ADR 0051).</summary>
    [HttpPut("accounts/{id:guid}/identity")]
    [ProducesResponseType<AccountIdentityResource>(StatusCodes.Status200OK)]
    public ActionResult<AccountIdentityResource> LinkIdentity(Guid id, LinkIdentityRequest request) =>
        AccountIdentityResource.From(_identities.Link(id, request.Subject, Actor), current: true);

    [HttpDelete("accounts/{id:guid}/identity")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult UnlinkIdentity(Guid id)
    {
        _identities.Unlink(id, Actor);
        return NoContent();
    }

    [HttpPut("accounts/{id:guid}/password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult SetPassword(Guid id, SetPasswordRequest request)
    {
        _accounts.SetPassword(id, request.Password, Actor);
        return NoContent();
    }

    [HttpDelete("accounts/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public IActionResult DeleteAccount(Guid id)
    {
        _accounts.Delete(id, Actor);
        return NoContent();
    }
}
