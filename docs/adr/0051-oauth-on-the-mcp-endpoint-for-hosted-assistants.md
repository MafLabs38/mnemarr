# 0051 — OAuth on the MCP endpoint, for hosted assistants

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-02
- **Spec**: D-71 (follows [0050](0050-the-mcp-server-is-the-official-sdk-as-portarrs-is.md); the same recipe as Portarr's ADR 0028)

## Context

An assistant of claude.ai (the web, the desktop app, the phone) connects to a remote MCP server by OAuth, not by a key typed in a header: the "custom connector" asks the server how to sign in, sends the person to the identity provider, and presents the access token it gets back. A fixed header with a key is a beta that is not available to everyone. Claude Code keeps using keys.

Mnemarr answered a call with no credential with a 403, which tells such a client nothing; claude.ai starts the sign-in only on a 401 that says where the description of the server is (RFC 9728). Portarr, the sister product, does it already (its ADR 0028), through a Keycloak realm: one client for claude.ai, and one scope per MCP server whose audience is the address of that server (here a scope named `mnemarr-mcp`, whose audience is the address of `/mcp`). Which provider and which addresses is the deployment's: the product takes an issuer, an audience and a scope.

## Decision

1. **Mnemarr is an OAuth protected resource (RFC 9728), off by default.** `MNEMARR__MCP__OAUTH__AUTHORITY` (the issuer, a realm), `…__RESOURCE` (the public address of `/mcp`, which is also the audience a token must carry) and `…__SCOPE` (default `mnemarr-mcp`). Half a configuration, or an unsafe address (http outside a loopback), stops the start.
2. **It publishes its description** at `/.well-known/oauth-protected-resource` and `…/mcp`, without signing in (nothing is mapped while OAuth is off), and **a call with no credential is answered 401** with `WWW-Authenticate: Bearer realm="mnemarr", resource_metadata="<the address of the resource>/.well-known/…", scope="mnemarr-mcp"`: the address is that of the configured resource, never the `Host` a proxy rewrote. With OAuth off the 401 asks for a key as before, without the address.
3. **A token is accepted on `/mcp` only**, validated as a JWT of the configured issuer, for the configured audience, signed with the keys of the issuer. The REST API keeps taking a session or a key. A bearer that looks like a JWT goes to the token handler, a key to the key handler and a cookie to the session: they do not overlap.
4. **The subject of a token is linked to a person's account by an administrator**: the Accounts page has an "Assistant sign-in" button for each person, where the administrator pastes the subject (`PUT /api/v1/accounts/{id}/identity`, audited). A token with a linked subject acts as that account, **with its role as it is now** and the audit says "via oauth" (the same rights as the person has in the interface, writing tools included when the operator turned them on: the connector asks the person's approval tool by tool). A token is the person's, like their session: it reaches every source that their role allows. Narrowing to some sources is what the keys of a service account are for. The account must be enabled and a person's: a service account has keys, an account of Mnemarr itself is never linked. One identity is one account.
5. **A valid token that no account is linked to is refused with a 403**, and written once per subject and per ten minutes in the audit log (`mcp.oauth-unlinked`, with the subject and the name the provider gives): the administrator reads the subject there and links it. The first connection of a person therefore fails once, on purpose.
6. **`/mcp` is held to the header of a browser only when the request carries a cookie.** The rule of ADR 0016 (a write that rides on a session must carry `X-Mnemarr-Request`) protects against a cross-site form that sends the cookie. A call with no cookie has nothing of a person's to ride on, and a client that has to be told how to sign in cannot have sent a header of ours: before this, a call with no key and no header got a 403 before the authentication was even asked.

## Alternatives considered

- **Dynamic client registration (anyone creates clients in the realm)**: refused: anyone could then create clients in the realm; the connector uses a client registered beforehand for claude.ai (its identifier, and its secret when the provider wants one, are pasted once in the connector).
- **Creating the account of a person at their first token**: the audit would then hold accounts nobody asked for, with a role to choose; an administrator linking a known account keeps the rights deliberate.
- **Linking by the e-mail or the name in the token**: those are claims a provider can let a person change; the subject is the stable one.
- **A shared package with Portarr**: decided against on 2026-12-01; the recipe, the names and the structure are the same, each product keeps its own code.

## Consequences

- **A deployment turns it on in three steps**: the three variables (after the image that carries this is deployed), the paths `/.well-known/oauth-protected-resource*` published outside the single sign-on with `/mcp` (see `docs/network.md`), and the administrator linking their account the first time (the audit shows the subject).
- A change of a role or the disabling of an account takes effect at the next call: tokens are short, and the account is read each time.
- The identity provider and Mnemarr must both be reachable from the cloud of the assistant (claude.ai calls from the published ranges of Anthropic): the proxy that publishes `/mcp` must let them through.
- `account_identities` (schema step 27) holds the links; deleting an account deletes its link.
