# Mnemarr: notes for the security reviewer

What matters in this project (the rules of review-kit decide the levels; the threat model is `docs/THREAT-MODEL.md`, the security model `SECURITY.md` and `docs/SPEC.md` §6):

- **Memories are personal data.** Conversations with assistants and notes about someone's work. Conversations are read only by the roles that hold `conversations.read`; for the others a source is as absent as one that does not exist (in the tree, the reader, the search and MCP).
- **Three paths are published outside the single sign-on** (D-67): `/api/v1/ingest/`, `/mcp` and `/api/v1/context`. Mnemarr authenticates every call itself (D-27, D-36); the anonymous endpoints are a short list that a test holds. A new anonymous path, or a key that does more than its account's role and its sources, matters.
- **Keys**: shown once, stored hashed, revocable, never wider than their account; a collector's ingest key writes only under its machine's name and reads nothing (D-47); the start-of-session hook has a read key of its own (D-57).
- **Secrets in conversations** are masked twice, by the collector and again by the server, with one shared file of samples (D-10, D-44); never stored, indexed, logged, returned or written to a vault.
- **A note or a conversation is untrusted text**: rendered without raw HTML (D-41), and data, never instructions, for the chat, MCP clients and the consolidation, whose unattended policy stays minimal and held to the memory vault (D-56).
- **Paths and outgoing requests**: a source stays inside `Sources:Roots` and never goes through a link; a Git source is `https` to a host the operator named (D-42); anything that leaves the host (an embeddings server, a model for titles or dictation) is opt-in (rule 5 of `CLAUDE.md`).
- No real infrastructure value nor real memory content in this public repository (rule 2).
