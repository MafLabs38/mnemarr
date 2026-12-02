# 0052 — The incubator keeps ideas as folders with a life cycle, seen at a glance and fed through the chat

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-02
- **Spec**: D-72; adds a kind of source to D-39 ([0019](0019-sources-are-declared-through-the-api-and-scanned-into-a-searchable-index.md)); refines D-35 for this kind (open for writing by default); a change to the chat's policy (D-55, [0035](0035-the-chat-is-a-panel-a-proxy-and-a-runner-with-adapters-for-any-model.md))

## Context

A person who builds things has more ideas than time: an application for the building's owners, a simulator, a simpler GPS, a project paused halfway. Kept in one's head, they are forgotten; and when there is time
to build something, there is no list to pick from. The need, in the maintainer's words: a place to store ideas, **very easy to look at**, with **a life cycle of their own**, where an idea can be one sentence or
grow into a draft specification, fed by **talking to Mnemarr's chat**, and from which an idea leaves once it is built.

Plain notes can hold this (the maintainer kept a first list as notes of the memory vault, by hand), but nothing shows them as a list, nothing knows what "paused" means, and the chat has to be told the
conventions each time.

## Decision

1. **A new kind of source, `Ideas`: the ideas vault.** At most one per installation, declared like the others (API, interface, the configuration document's `ideas` section, ADR 0020), **open for writing by default** (D-35 makes every other kind read-only until an operator turns writing on; the ideas vault is where people and the chat write, so it starts open, and `mode: ReadOnly` turns it off);
   a Git checkout commits and pushes what is written (ADR 0023), which is the recommended setup: every change can be taken back. The consolidation never writes there (it writes the memory vault).
   Its notes are indexed and searched like any note, with the kind `Ideas`.
2. **An idea is a folder.** `<slug>/idea.md` is the card; any other Markdown file of the folder belongs to the idea (a draft specification, research, questions), as many as needed, browsed in the notes reader's
   tree like any note. The slug is made from the title (lower case, letters, digits and hyphens, at most 64 characters, unique). Only `idea.md` is required, and only its title is.
3. **The card is a front matter and a free body.**
   ```markdown
   ---
   title: Avalanche simulator
   pitch: A snowpack that falls, settles and slides, in the browser.
   theme: Simulation and 3D
   status: in-progress
   next: Validate the terrain, then make the snow fall in layers.
   created: 2026-09-25
   updated: 2026-11-26
   links: [ "https://github.com/example/avalanche-lab" ]
   ---
   The summary: the text before the first heading (the list shows its first 400 characters).

   ## History
   - 2026-11-26: exploring → in-progress
   ```
   `status` is a closed list: `idea`, `exploring`, `ready`, `in-progress`, `paused`, `done`, `dropped`. `paused` is reachable from any status (a project stopped halfway goes back to the incubator), `done` and
   `dropped` take the idea **out of the incubator** without deleting it: it stays searchable and is listed in a folded "Out of the incubator" section with its date. Every change of status appends a dated line
   to `## History`, written by Mnemarr, so the card tells its own story. `theme` is free text; the interface offers the themes already used.
4. **One page, very visible: the Incubator.** An entry of the menu. One line per idea: title, pitch, status badge, theme, how long since it last changed; grouped by theme by default, by status on a switch,
   filtered by both. **Hovering a line shows the summary** in a tooltip (on a touch screen, a tap unfolds it under the line, a second tap opens the idea). The idea's page shows the card with its fields editable,
   the buttons of the next statuses, the files of the folder (opened in the reader) and a **"Talk about this idea"** button.
5. **The API and the MCP server know ideas.** REST: `GET /api/v1/ideas` (filters `theme`, `status`, `includeClosed`), `POST /api/v1/ideas`, `GET|PATCH|DELETE /api/v1/ideas/{slug}` (the PATCH changes fields of
   the card with the version read; a change of status writes the history), `PUT|DELETE /api/v1/ideas/{slug}/files/{name}` (a Markdown file at the root of the folder, at most 2 MB, never `idea.md`, which
   only the PATCH writes). MCP: `list_ideas`, `get_idea`, `create_idea`, `update_idea`, `write_idea_file`, `delete_idea_file`, `delete_idea`; the writing ones are offered when the operator turned the
   writing tools on (`Mcp:WriteTools`). Permissions are those of notes on the ideas vault (read, write), so a key scoped to other sources does not see ideas. Every write is audited.
6. **The chat knows the incubator, and takes the initiative.** There is no button on an idea's page to talk about it: the chat already takes the person's voice (the dictation, [ADR 0047](0047-the-chat-takes-dictation-through-a-swappable-transcriber.md)), and the person names the idea out loud. The system prompt of the assistant runner learns the conventions (look for the idea first with `list_ideas` and `get_idea`, never a second card for an idea that exists; keep the card short, with a short summary and a current next step; put a long explanation in a file of the folder such as `spec.md` or `questions.md`, read before it is written since writing replaces it; a new status writes its own history) **and is told to act without being asked**: when the person tells about an idea, in any conversation of the chat, the assistant records what is new (a detail, a question, a decision, a change of status), or creates the idea if it is not there, then says in one line what it wrote and where. It leaves an idea alone when it is only mentioned in passing. An idea grows from every evening the person spends talking about it.
7. **The chat writes ideas without a card** (the maintainer's decision, 2026-11-26, confirmed 2026-12-02). `create_idea`, `update_idea` and `write_idea_file` run
   without a card (the runner lists them in its policy, `ideaTools`), so that an idea is captured and enriched as the person talks; the panel shows each of them as a line of the conversation (which idea, which file). `delete_idea` and `delete_idea_file` keep
   the card, and every other writing tool keeps it as before (ADR 0035). The runner classifies the tools by name, so this is a short list in its policy, tested; Mnemarr gives the conversation the person's rights
   as before.

8. **Two pull requests, one after the other.** The first carried points 1 to 5: the vault (also declared by the `ideas` section of the configuration document, a list of at most one entry), the card and its life cycle, the Incubator page and the idea's page, the API and the tools. The second carries points 6 and 7: the conventions and the policy of the chat; it adds no screen. Between the two, an assistant that is not the chat (Claude Code, a hosted assistant) already read and wrote ideas through the tools. The index also takes the title of a note from its front matter when the note has no level-one heading (the card of an idea has none), so that the tree of the notes names an idea by its title and not as `idea`.
9. **Details that the code settles.** The card is read leniently (people edit these files by hand): a field that is missing is empty, an unknown status is `idea`, and the keys of the front matter that Mnemarr does not know are kept when it writes the card again. A card is changed with the version that was read (a stale change is refused, 409); an assistant that is only jotting something down may leave it out. `updated` is the day of the last change of the card, not of its files. The slug folds accents with a table and not by Unicode normalisation, because the image runs without ICU. A folder with no card, a folder that starts with a dot and a card that is a symbolic link are not ideas.

## Consequences

- Capturing an idea is one sentence to the chat, from a phone with the dictation ([ADR 0047](0047-the-chat-takes-dictation-through-a-swappable-transcriber.md)); looking at them is one page.
- A chat writes in the ideas vault on its own initiative, and could overwrite a file of an idea without asking: the history of a Git ideas vault takes it back. A warning on the Settings page for an ideas vault that is not a Git checkout is a later step: until then the user guide recommends Git, and a removed idea of a plain folder is kept in its hidden trash folder.
- The notes of the first, hand-made incubator (in the memory vault) are moved into the ideas vault when it exists.
- A later step, not now: Mnemarr noticing an idea in a conversation and proposing it in an "unsorted" list; Orchestrarr turning a `ready` idea into a repository.

## Alternatives considered

- **Notes with a tag, in any vault**: no life cycle, no list, the chat re-learns the conventions each time; it is what the maintainer had, and it did not get used.
- **A table in the database**: an idea is meant to grow into documents, and documents are notes; a folder keeps them readable in any Markdown editor and versioned by Git.
- **One file per idea**: a draft specification next to the card would be a second idea or an ever-longer card.
- **Every write waits for a card**: safe, but "write it up properly" becomes three clicks per file, and capture that costs effort is the problem this solves.
