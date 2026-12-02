# Network, ports and what is allowed

> Who connects to whom, on which port, in which direction, and with what proof of identity. Read it before opening a port or writing a firewall rule. The names below are examples (`mnemarr.homelab.example`).

## In one table

| From | To | Port | Direction (seen from the first) | What for | Proof of identity |
|---|---|---|---|---|---|
| **A collector** (a workstation or a server) | Mnemarr | 443 (HTTPS) | **outbound** | `POST /api/v1/ingest/enrol`, `/ingest/pair` and `/ingest/pair/poll`, `/ingest/conversations`, `/ingest/positions`, `/ingest/heartbeat` | the key of the machine (`X-Api-Key`); for `enrol`, a one-time code; for `pair`, a secret of its own and the approval of a person |
| An assistant | Mnemarr | 443 (HTTPS) | outbound | `POST /mcp` | an API key of a service account |
| A person | Mnemarr | 443 (HTTPS) | outbound | the interface and the API | a password (a cookie session), usually behind the proxy's single sign-on |
| Mnemarr | a Git host | 443 (HTTPS) | outbound | the Git sources | a named token; only the hosts in `Git:Hosts` |
| Mnemarr | an embedding server (optional) | 8390 (plain HTTP by default: HTTPS behind a proxy that holds the certificate, or HTTP on a network you trust) | outbound | `POST /v1/embeddings`: the texts to turn into vectors on a GPU ([embedding-server.md](embedding-server.md)) | a key in a file (bearer token); the server is never published outside the network of Mnemarr |
| A proxy in front of Mnemarr | Mnemarr | 8383 (HTTP) | inbound to the container | everything above, once the proxy ended TLS | none: this port is not published to the outside |

**Nothing listens on the network on a machine that runs a collector.** The collector needs no inbound rule, on Windows or anywhere else; it only makes outbound HTTPS calls. A firewall that lets a workstation browse the web already lets it collect. The one exception stays on the machine: when a person chooses *Link to a Mnemarr…* from the icon, the collector listens for up to thirty minutes on the **loopback address only** (`127.0.0.1`, a random port, under a secret path), to show a page in the person's own browser; nothing outside the machine can reach it.

## What a collector may reach, and how

- **One address for each Mnemarr it sends to** (ADR 0030): the one given to `link` or `enroll` (`--server`), over HTTPS. A plain `http://` address is accepted only for this machine itself (`localhost`), because the key is sent in a header at every call.
- **Paths**, all under `/api/v1/ingest/`: `install.ps1`, `install.sh` and `download/<system>` (anonymous: the installer and the program, which hold no secret; with a code and a machine the program carries them), `enrol` (anonymous, guarded by the code), `pair` and `pair/poll` (anonymous, guarded by a secret the machine made and by the approval of a person), `updates/<file>` and `installer/<system>` (anonymous: the feed of updates of the collector, its packages and its installer, the same for everybody, with no secret; only the files the installer makes are served, four at a time), `conversations` and `heartbeat` (guarded by the key). A key that belongs to a machine can send for that machine and for no other ([ADR 0027](adr/0027-machines-join-with-a-code-hold-a-key-bound-to-their-name-and-say-they-are-alive.md)).
- **Updates are taken over HTTPS, or from this very computer** ([ADR 0032](adr/0032-the-collector-is-installed-by-an-installer-and-updates-itself-from-the-mnemarr-it-sends-to.md)): an update is code that will run, so a plain `http://` address on a network never carries one, even when it is allowed for sending conversations.
- **A redirect is not followed by the collector** (with one exception: the requests for updates are made by Velopack's own client, which follows redirects; what it takes is checked against the checksum in the feed, which came over HTTPS, and a package that does not match is refused): a server that answers with a redirect cannot make the collector carry its key somewhere else.
- **A proxy** is used when the usual environment variables are set (`HTTPS_PROXY`, `ALL_PROXY`, `NO_PROXY`). A proxy that opens the TLS traffic and re-signs it breaks the verification of the certificate: allow Mnemarr's host through, or give the machine the certificate of the proxy.
- **The clock** of the machine matters to TLS: a machine whose time is far off cannot verify a certificate.

## What to publish, and what not to

[Decision D-27](adr/0010-external-exposure-and-delegated-backups.md): Mnemarr authenticates every call of the API and of MCP itself, so the endpoints that collectors and assistants use **may be published outside the proxy's single sign-on**, on a host name of their own, while the interface stays behind it.

| Path | Publish outside the single sign-on? | Why |
|---|---|---|
| `/api/v1/ingest/*` | yes | a collector has no browser; the key is its proof (the installer, the program, `enrol` and `pair` need none: the code or the secret is what is secret, and a person's approval is needed) |
| `/mcp` | yes | an assistant has no browser; the key (or, with OAuth on, the token of the identity provider) is its proof |
| `/.well-known/oauth-protected-resource` and `…/mcp` | yes, only when OAuth is on ([ADR 0051](adr/0051-oauth-on-the-mcp-endpoint-for-hosted-assistants.md)) | the description of the resource, public by design (RFC 9728): a hosted assistant reads it before it has anything to prove. The identity provider must be reachable from the cloud of the assistant too |
| `/api/v1/context` (exact) | yes | the start-of-session hook ([connect Claude](user/connect-claude.md)) has no browser; its read key, opt-in and revocable, is its proof ([ADR 0046](adr/0046-the-start-of-session-hook-is-published-like-ingestion-and-mcp.md)) |
| everything else (`/`, `/api/v1/*`, `/health/*`) | **no**: behind the single sign-on | the interface and the administration; the page `/link`, where a person approves a computer that asked to be linked, is part of it: it is opened in the browser of the person, who is signed in. The address of that page is built from `Collectors:PublicUrl` (the address given to collectors), so that address must reach the interface for a person: a Mnemarr whose collectors use a separate host name that publishes only the ingest prefix needs its own setting for it (not built: [ROADMAP](ROADMAP.md)) |

Rules of the proxy for those three paths: allow-list them by prefix (nothing else on that host name), forward the `X-Api-Key` and `X-Mnemarr-Request` headers, limit the size of a body (a batch is at most 8 MB), keep the response buffering of the proxy on (a client that reads slowly then does not hold one of the program writes of Mnemarr), and **limit the requests per address**: the proxy sees the real address of a caller, Mnemarr does not read forwarded addresses (behind two proxies it would trust a header anyone can write). With nginx, in the `http` context `limit_req_zone $binary_remote_addr zone=mnemarr:10m rate=10r/s;` and in the three locations `limit_req zone=mnemarr burst=40 nodelay;`. Mnemarr itself counts the wrong enrolment codes (ten a minute for the whole server, then a 429), throttles the sign-in, and writes at most four programs at the same time (a 429 with `Retry-After` for the others) ([ADR 0029](adr/0029-mnemarr-runs-for-real-programs-in-the-image-snapshots-of-the-database-and-brakes-on-the-public-endpoints.md)).

### The hook of an assistant

The hook ([connect Claude](user/connect-claude.md)) makes one `GET /api/v1/context` with a read key at the start of a session: it is the third path of the table above (D-67). What it returns is the most sensitive text Mnemarr gives (the thread and the end of the last conversation), so its key is a read key of its own, made for the hook, and revoked if a computer is lost.

### The size of a recording

With the dictation of the chat turned on, the proxy in front of the interface must accept a body as large as `Transcription:MaxMegabytes` plus 64 KB for the form (11 MB with the default of 10), or a recording gets the proxy's own 413, which Mnemarr never sees nor audits. nginx accepts 1 MB by default (`client_max_body_size 11m;`, or the `nginx.ingress.kubernetes.io/proxy-body-size` annotation of its Kubernetes ingress); Traefik and Caddy set no limit by default; HAProxy and cloud load balancers have their own setting.

### Without a single sign-on

A Mnemarr whose interface is not behind a single sign-on is protected by its own password and its lockout. That is enough for notes; but with the dictation of the chat turned on ([ADR 0047](adr/0047-the-chat-takes-dictation-through-a-swappable-transcriber.md)), whoever has a password can also spend the transcription key, within the cap per person per day: a single sign-on in front of the interface is recommended before turning it on. Mnemarr cannot check that it is there; the cap and the audit are what it holds itself.

## Try it on a home network without TLS

A Mnemarr served over plain HTTP (a developer's sandbox, a first try at home) shows a warning when a machine is added, and the line it gives carries `--allow-insecure-http`: the collector then accepts the `http://` address, and the key travels without encryption on your network. That is a choice of the person, said in the page; leave it for a network you trust. For anything else serve Mnemarr over HTTPS, and the warning and the flag disappear. An SSH tunnel (`ssh -N -L 8384:127.0.0.1:8384 user@mnemarr-host`, then `--server http://localhost:8384`) keeps the key encrypted without TLS, for those who are at ease with it.

## Not decided here

How an installation publishes these two prefixes (a reverse proxy, a host name, the certificate) is the operator's own infrastructure as code, in a repository of theirs. This page says what must be allowed; it does not name anybody's hosts. [The runbook](runbook.md) says what to do once it runs.
