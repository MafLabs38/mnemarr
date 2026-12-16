# Threat model

> Read by the review agents of review-kit: a finding is blocking only when an attacker named here can reach an asset named here, past the barriers listed here. One page; the maintainer decides what is in it. *(Draft of 2026-11-30, to be confirmed by the maintainer.)* The full security model is in [SECURITY.md](../SECURITY.md) and [SPEC.md](SPEC.md) §6.

## What is protected

1. **What people and assistants said and wrote**: conversations and notes are personal data (someone's work, their projects, what they pasted). A caller reads only what its role and its key's sources allow; conversations only with `conversations.read`.
2. **Secrets**: those pasted into a conversation (masked before they are stored, indexed or returned), and Mnemarr's own: sessions, API keys of people, assistants and machines, Git credentials, the runner's shared secret and the model credentials it holds, the keys of an opt-in provider (titles, dictation). None may reach a note, a log, an audit entry, a response or a commit.
3. **The integrity of the memory**: the memory vault is written by Mnemarr alone (D-14); a note changes only through the writer of notes, by an account allowed to write that source; what an assistant is told at the start of a session comes from that memory.
4. **The host**: Mnemarr is not taken over, nor made to read outside its folders or call where the operator did not allow, through what it reads.

## Who may attack, and how

- **Someone on the Internet** who reaches the three paths published outside the single sign-on (`/api/v1/ingest/`, `/mcp`, `/api/v1/context`, D-67), with no key, a revoked key or a stolen one.
- **A compromised machine** that holds a collector's ingest key, or **an assistant (an MCP client)** that holds a key: it may try to read beyond its role and its sources, or to write as another machine.
- **A signed-in person** with a narrower role who tries to reach what their role does not give.
- **The content of a note or a conversation** (a web page pasted, a tool's output, a repository read, a satellite's turns), written by a stranger: it may try to steer a model that reads it (the chat, the consolidation, an assistant that reads it over MCP), or to run script in the interface.

## Out of scope

- An attacker who already holds the host, the data folder, an administrator account or the operator's reverse proxy and single sign-on.
- What an outside assistant does with its own tools after it read a note: its tool policy is its own. Mnemarr's part is to serve the note as data, within the key's scope.
- What leaves the host to a provider the operator chose to turn on (an embeddings server, a model for titles, dictation): it is the operator's choice, off by default.
- The maintainer's own machine and development sandbox; a flood beyond the brakes (the per-address limit is the proxy's, D-49).

## Barriers that already hold

- Every call is authenticated by Mnemarr itself; the anonymous endpoints are a short list that a test holds, and a fallback policy requires a sign-in (D-27, D-36). Permissions are read on every request; keys are shown once, stored hashed, revocable, never wider than their account and narrowed to sources.
- An ingest key writes only under its machine's name and reads nothing (D-47); the start-of-session hook has a read key of its own, opt-in (D-57).
- Secrets are masked by the collector and again by the server, with one shared set of rules (D-10, D-44).
- A note is rendered as untrusted text: no raw HTML, a short list of link schemes, a strict Content-Security-Policy (D-41); a formula is drawn by KaTeX with `trust` off, bounded in size and length, built with DOM nodes and never parsed as HTML (D-76).
- The consolidation acts as an account of its own, with a token for the run, writes in the memory vault only and never deletes (D-56); the chat's token opens only the MCP server, as the person (ADR 0035); MCP tools that change settings are off by default (D-20).
- A source stays inside `Sources:Roots` and never goes through a link; a Git source is `https` to a host the operator named (D-42); a configuration document is read strictly (ADR 0020).
- The image runs as a non-root user with no shell. The review agents of CI run in a job with no write permission, read the repository only, write no file (the report is the model's final message) and have no shell; a job with no model publishes and withholds a report that looks like it carries a secret; the diff they read is prepared by a step with no model (the action of `MafLabs38/review-kit` that `.github/workflows/ai-review.yml` pins), and pull requests from forks get no secret.
