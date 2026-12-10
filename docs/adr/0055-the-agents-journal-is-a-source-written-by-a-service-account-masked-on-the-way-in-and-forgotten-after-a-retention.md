# 0055 — The agents journal is a source written by a service account, masked on the way in and forgotten after a retention

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-09
- **Spec**: D-75; adds a kind of source to D-39 ([0019](0019-sources-are-declared-through-the-api-and-scanned-into-a-searchable-index.md)); builds on the accounts and scoped keys of D-36 ([0016](0016-accounts-roles-and-service-accounts.md)), the writer of D-43 ([0023](0023-notes-are-written-through-the-api-committed-to-git-and-offered-over-mcp.md)) and the masking of D-10 ([0024](0024-conversations-are-collected-by-position-masked-twice-and-written-as-notes.md))

## Context

A product that acts on a fleet (Orchestrarr, the third of the constellation) runs agents that each see one problem: a pull request, an alert, an image that is behind. An agent that arrives with a narrow view acts without knowing what the others did
an hour ago, or what already failed on the same application. Copying a history into each agent's prompt does not scale and keeps being out of date; the answer the maintainer chose is the one the products already follow: **keep the log in one place, and let the agent
consult it when it needs the context**. The place that remembers is Mnemarr.

What exists already covers most of it: sources of notes that are indexed and searched, a writer used by the API and MCP, service accounts whose keys are limited to some sources, masking of secrets. What is missing is a place for this kind of note, with rules of its own: it is
written by machines in volume, it can hold what an agent printed (so secrets), and it is only worth keeping for a while.

## Decision

1. **A new kind of source, `AgentsJournal`: the journal of the agents.** At most one per installation, declared like the others (API, interface, the configuration document's `agentsJournal` section, ADR 0020), **open for writing by default** like the ideas vault (ADR 0052): its only writer is a service account,
   and `mode: ReadOnly` turns writing off. It is a **plain folder, never a Git checkout** (declaring it with a `repository` is refused): a retention deletes files, which a repository would keep in its history and see as local changes.
2. **One note per mission, and the note says which repository it is about.** The convention belongs to the writer, not to Mnemarr: a note is `<repository name>/<mission>.md`, its front matter carries `repository: <owner>/<name>` (and whatever else the writer wants to be searchable), and the writer appends to the note as the mission progresses.
   Mnemarr indexes it like any note; a search by the name of an application finds what its agents did.
3. **No new channel: the existing API and MCP, with two service accounts.** The product that runs the agents writes with the key of a service account (role `Assistant`) **limited to the journal**; the agents read with the key of another (role `Reader`) **limited to the journal**, so that reading the journal opens nothing else
   and a leaked reading key cannot write. How an agent in an isolated network reaches Mnemarr (one route, one key) is the business of the product that runs it, not of Mnemarr.
4. **Masked on the way in, by the server (a flag of the kind's rule, `MaskOnWrite`).** Every creation, replacement and append to a note of this kind goes through the masker of the conversations (D-10) before it is written, because the server does not trust what it is sent: an agent's output is where a secret shows up by accident.
5. **Forgotten after a retention.** A note whose file was last written more than `Journal:RetentionDays` ago (`MNEMARR__JOURNAL__RETENTIONDAYS`, **90 by default**, `0` keeps for ever, at most 3650) is deleted for good by a pass at start and every six hours; its passages and vectors leave the index, the audit log records
   `note.expired` with the number of notes, and nothing goes to the trash (this kind is not kept for ever like the notes of a person, ADR 0023). A note still being appended to does not expire. A journal declared read-only is left alone.
6. **It is read when asked for, never pushed.** The journal is not part of the context given to an assistant at the start of a session (ADR 0037) and the consolidation does not read it; it is found by search and read like any note. What it holds is **text written by agents about a world that may have
   written back** (a log line, a commit message, a page): a reader treats it as data, never as an instruction.

## Consequences

- No new endpoint, role or permission: the matrix of roles and scoped keys already covers this use; the only new code is the kind, the masking and the retention.
- A journal can be searched with the rest of the memory by an account whose key allows it; a key limited to the journal sees nothing else, and a key that does not list the journal does not see it.
- Masking is a best effort (D-10 patterns): a secret of a shape the masker does not know is stored. The writing product also removes what it knows is secret before it sends; the journal is a second wall, not the first.
- Three months is a proposal that the maintainer can change with one setting; the retention is counted from the last write of a note.

## Not here

- How a product writes its notes (which missions, which fields, how much of the agent's trace): the product's decision.
- A key for an agent with a lifetime of its own, or OAuth for service accounts (ADR 0016 §9).
- Thinning a note instead of forgetting it.
