# Architecture Decision Records

One file per structural decision, numbered in order: `NNNN-title.md`. Each ADR matches a `D-xx` row in the [spec](../SPEC.md#2-decisions).
An accepted ADR is never edited to change its decision: a new ADR supersedes it.

| ADR | Decision | Spec |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions | — |
| [0002](0002-arr-like-stack-and-external-helpers.md) | *arr-like stack: one container, .NET API, React frontend; external helpers in any language | D-01, D-02 |
| [0003](0003-git-hosted-markdown-vaults-split-by-audience.md) | Markdown vaults hosted in Git, split by audience | D-03, D-04, D-05 |
| [0004](0004-raw-conversations-outside-git.md) | Raw conversations stay outside Git, on a fast local disk | D-06, D-07 |
| [0005](0005-collector-agent.md) | A collector agent on every machine where an assistant runs | D-08, D-09, D-10 |
| [0006](0006-api-first-with-mcp-on-top.md) | The API exposes every capability; the MCP server sits on top, with memory tools and administration tools | D-19, D-20 |
| [0007](0007-assistant-runner-headless-agent-cli.md) | An assistant runner: a headless agent CLI behind an adapter, in an optional container; chat and consolidation | D-21, D-22 |
| [0008](0008-same-quality-chain-as-portarr.md) | The same quality chain and delivery as Portarr | D-23, D-24 |
| [0009](0009-embedded-vector-search-and-local-embeddings.md) | Embedded vector search and local embeddings, both behind interfaces | D-25, D-26 |
| [0010](0010-external-exposure-and-delegated-backups.md) | External exposure without single sign-on, and backups delegated to a backup tool | D-27, D-28 |
| [0011](0011-default-port.md) | Default port 8383 | D-29 |
| [0012](0012-vector-store-and-embeddings-spikes.md) | Vector store and embeddings model: results of the two spikes | D-30, D-31 |
| [0013](0013-releases-with-semantic-release-consumed-by-pulling.md) | Releases are decided by semantic-release from main, and consumed by pulling | D-33 |
| [0014](0014-the-agent-merges-technical-pull-requests.md) | The agent merges technical pull requests; the maintainer decides verticals, releases and the rules themselves | D-34 |
| [0015](0015-sources-are-read-write-capable.md) | Sources are read-write capable: Mnemarr writes in the document repositories it owns and proposes changes elsewhere | D-35 |
| [0016](0016-accounts-roles-and-service-accounts.md) | Accounts, permission-based roles and service accounts | D-36 |
| [0017](0017-a-notes-reader-in-the-interface.md) | A notes reader in the interface | D-37 |
| [0018](0018-storage-layer-ado-net-and-numbered-schema-steps.md) | Storage layer: ADO.NET over SQLite, a schema in numbered steps | D-38 |
| [0019](0019-sources-are-declared-through-the-api-and-scanned-into-a-searchable-index.md) | Sources are declared through the API and scanned into a searchable index | D-39 |
| [0020](0020-configuration-as-code.md) | Configuration as code: a YAML document, applied through the API or as a file | D-40 |
| [0021](0021-the-reader-reads-links-from-the-index-and-renders-notes-as-untrusted-text.md) | The reader reads links from the index and renders notes as untrusted text | D-41 |
| [0022](0022-git-sources-are-cloned-and-pulled-in-process-over-https.md) | Git sources are cloned and pulled in-process, over HTTPS with a named token | D-42 |
| [0023](0023-notes-are-written-through-the-api-committed-to-git-and-offered-over-mcp.md) | Notes are written through the API, committed to Git, and offered to assistants over MCP | D-43 |
| [0024](0024-conversations-are-collected-by-position-masked-twice-and-written-as-notes.md) | Conversations are collected by position, masked twice, and written as notes | D-44 |
| [0025](0025-the-collector-is-a-service-per-machine-enrolled-by-a-code-and-configured-from-the-server.md) | The collector is a service on each machine, enrolled by a code, and configured from the server | D-45 |
| [0027](0027-machines-join-with-a-code-hold-a-key-bound-to-their-name-and-say-they-are-alive.md) | Machines join with a code, hold a key bound to their name, and say they are alive | D-47 |
| [0028](0028-the-title-of-a-conversation-is-its-own-written-by-a-model-or-typed-by-a-person.md) | The title of a conversation is its own: the first sentence, a model's, or a person's | D-48 |
| [0029](0029-mnemarr-runs-for-real-programs-in-the-image-snapshots-of-the-database-and-brakes-on-the-public-endpoints.md) | Mnemarr runs for real: programs in the image, snapshots of the database, brakes on the public endpoints | D-49 |
| [0030](0030-a-collector-sends-to-several-mnemarr-and-links-to-one-by-asking-and-being-approved.md) | A collector sends to several Mnemarr, and links to one by asking and being approved | D-50 |
| [0031](0031-a-machine-is-a-computer-not-a-name-it-is-deleted-in-two-ways-and-installed-once-for-everyone.md) | A machine is a computer, not a name; it is deleted in two ways; the collector is installed once, for everyone | D-51 |
| [0032](0032-the-collector-is-installed-by-an-installer-and-updates-itself-from-the-mnemarr-it-sends-to.md) | The collector is installed by an installer and updates itself from the Mnemarr it sends to | D-52 |
| [0033](0033-the-page-of-approval-fills-in-the-code-from-the-address-and-a-known-machine-is-taken-over-by-writing-its-name.md) | The page of approval fills in the code from the address, and a known machine is taken over by writing its name | D-53 |
| [0034](0034-search-by-meaning-is-computed-on-the-host-and-merged-with-the-words-by-rank.md) | Search by meaning is computed on the host and merged with the words by rank | D-54 |
| [0035](0035-the-chat-is-a-panel-a-proxy-and-a-runner-with-adapters-for-any-model.md) | The chat is a panel, a proxy and a runner, with an adapter for each kind of model | D-55 |
| [0036](0036-the-consolidation-reads-new-turns-and-writes-notes-of-the-memory-vault-as-an-account-of-its-own.md) | The consolidation reads the new turns and writes notes of the memory vault as an account of its own, through the runner | D-56 |
| [0037](0037-an-assistant-is-told-what-the-memory-knows-when-it-opens-a-session.md) | An assistant is told what the memory knows when it opens a session | D-57 |
| [0038](0038-a-new-session-resumes-the-thread-of-the-last-one.md) | A new session resumes the thread of the last one: a rolling digest that fades with age, and the end of the last conversation | D-59 |
| [0039](0039-a-passage-is-embedded-once.md) | A passage is embedded once: the index keeps what did not change, and the vectors are kept by the hash of their text | D-60 |
| [0040](0040-the-vectors-can-be-computed-by-a-server-on-a-gpu.md) | The vectors can be computed by a server on a GPU, and Mnemarr falls back to its own CPU | D-61 |
| [0041](0041-a-satellite-sends-a-neutral-format-and-can-ask-a-person-for-attention.md) | A satellite sends a neutral format, is not consolidated by default, and can ask a person for attention | D-62 |
| [0042](0042-mnemarr-writes-to-a-person-through-a-swappable-notification-sender.md) | Mnemarr writes to a person through a swappable notification sender | D-63 |
| [0043](0043-a-long-note-stays-a-note-and-a-search-holds-each-note-to-its-share.md) | A long note stays a note, and a search holds each note to its share | D-64 |
| [0044](0044-the-menu-says-which-environment-it-is-with-a-name-a-logo-and-the-version.md) | The menu says which environment it is: a name, a logo and the version | D-65 |
| [0045](0045-the-embedding-server-gives-the-video-memory-back.md) | The embedding server gives the video memory back: after each batch, and entirely when nobody asks | D-66 |
| [0046](0046-the-start-of-session-hook-is-published-like-ingestion-and-mcp.md) | The start-of-session hook is published like ingestion and MCP, and the interface stays behind the single sign-on | D-67 |
| [0047](0047-the-chat-takes-dictation-through-a-swappable-transcriber.md) | The chat takes dictation through a swappable transcriber, with a catalog of models as configuration | D-68 |
| [0048](0048-the-review-agents-come-from-review-kit-and-follow-its-rules.md) | The review agents come from review-kit and follow its rules | D-69 |
| [0049](0049-the-notes-reader-is-an-explorer-tree-and-no-longer-shows-tags.md) | The notes reader is an explorer tree and no longer shows tags | D-37 |
| [0050](0050-the-mcp-server-is-the-official-sdk-as-portarrs-is.md) | The MCP server is the official SDK, as Portarr's is | D-70 |
| [0051](0051-oauth-on-the-mcp-endpoint-for-hosted-assistants.md) | OAuth on the MCP endpoint, for hosted assistants | D-71 |
| [0052](0052-the-incubator-keeps-ideas-as-folders-with-a-life-cycle.md) | The incubator keeps ideas as folders with a life cycle | D-72 |
| [0053](0053-the-courses-are-the-knowledge-vaults-read-in-a-tab-of-their-own.md) | The courses are the knowledge vaults, read in a tab of their own | D-73 |
| [0054](0054-a-diverged-git-source-is-merged-and-its-conflicts-are-settled-by-the-assistant.md) | A diverged Git source is merged, and its conflicts are settled by the assistant | D-74 |
| [0055](0055-the-agents-journal-is-a-source-written-by-a-service-account-masked-on-the-way-in-and-forgotten-after-a-retention.md) | The agents journal is a source written by a service account, masked on the way in and forgotten after a retention | D-75 |
| [0056](0056-formulas-are-drawn-by-katex-from-the-dollars-of-obsidian.md) | Formulas are drawn by KaTeX, from the dollar signs of Obsidian | D-76 |
| [0057](0057-the-pipeline-waits-for-nothing-it-does-not-need.md) | The pipeline waits for nothing it does not need | D-77 |
