# 0050 — The MCP server is the official SDK, as Portarr's is

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-02
- **Spec**: D-70 (supersedes the "written by hand" clause of point 9 of [0023](0023-notes-are-written-through-the-api-committed-to-git-and-offered-over-mcp.md))

## Context

ADR 0023 wrote Mnemarr's MCP server by hand: a controller of about 130 lines that decoded JSON-RPC itself, a list of tools with their argument schemas written as JSON, and a list of protocol versions kept by hand (it stopped at `2025-06-18`). It said so: "the official C# SDK was the alternative; it is the right choice while the server is stateless and offers tools only; resources, prompts or streaming are the trigger to move to the SDK".

The trigger came from elsewhere. Portarr, the sister product, serves its MCP with the official SDK (`ModelContextProtocol.AspNetCore`), and the maintainer wants the three products to share that brick (2026-12-02). Connecting an assistant of claude.ai needs what the hand-written server lacks: an answer that carries the way to sign in (the next ADR), and a protocol that follows the versions that clients speak. The two servers did not do the same thing in the same way.

## Decision

1. **The server is the official SDK**, version 2.3.0, the same as Portarr's: the Streamable HTTP transport **without a session** (`Stateless`), so that every request stands alone and nothing is kept between two. The protocol versions and the shape of the messages are the library's.
2. **A tool is a method**, with its description and the description of each argument as attributes, in the same style as Portarr: `NoteTools` (list sources, search, list and read notes, tags, and the five that write), `SourceTools` (status, and the tools that look after sources) and `CollectorTools` (the request for a machine to join). The names of the tools and of their arguments (snake case) are those of the first version: no assistant, no prompt and no runner changes.
3. **What a tool needs is declared on it** (`[McpAccess(permission, Writes, SourceTool, Job)]`) and enforced by one filter, as in Portarr: the tools that a caller sees are what the permissions of their key allow, the writing ones only when the operator turned them on (`Mcp:WriteTools`, still a setting of the environment and never of the API), the ones that look after sources only with their own switch (`Mcp:SourceTools`). A job (the consolidation) is offered the tools that change a note, whatever those switches say, never one that removes a note, and it writes in the memory vault only. **A tool that declares nothing is denied**: a new one cannot be forgotten.
4. **The answers keep their shape.** A tool returns the same fields as before, as JSON in the text of its result; a refusal of the services (a stale version, a read-only source, a source out of scope) is a tool error the assistant can read, with its own words. A missing argument is told by its name. A tool that does not exist for the caller answers as an error, and nothing runs.
5. **The runner's client reads the answer of the SDK.** The transport answers a call as an event stream with the JSON-RPC answer in it, which the minimal client of the runner of the chat (`agent/src/mcpClient.ts`) did not read: it now accepts both a JSON body and an event stream. The CLIs (Claude Code, the consolidation) already did.

## Alternatives considered

- **Keep the hand-written server and add the sign-in answer to it**: a second implementation of the protocol to keep in step with the versions of the clients, for what the SDK does and that Portarr already runs.
- **A shared package with Portarr** (the access filter and the sign-in): decided against on 2026-12-01 (separate repositories, each with its own authentication code); the SDK is the part they share, and the structure and the names are the same. A package may come when a third product needs it.

## Consequences

- **Supersedes the clause of 0023 §9** that says the server is written by hand, about 300 lines, and keeps a list of protocol versions: the library does. The rest of 0023 holds, notably the switch of the writing tools and the audit.
- **What clients may notice**: `initialize` with no capabilities is refused (the library requires what the protocol requires); an unknown tool or a call with no name is an error of the protocol, and a call with no key is answered 401. `GET /mcp` answers 404 (no stream, no session) where it answered 405.
- A new version of the protocol reaches Mnemarr by updating the package, as for Portarr.
