# Mnemarr: notes for the architecture reviewer

- **The constellation** (D-15, rule 4 of `CLAUDE.md`). Mnemarr remembers; it does not observe or describe the fleet (Portarr) and does not act on it (Orchestrarr). A change that stores machines, networks or deployments as such goes against D-15.
- **The memory vault has one writer** (D-14, D-43): Mnemarr, through one writer of notes; people with `notes.write` only where the source is open for writing. **Everything is automatic** (D-16): a manual step where the product promises automation is a step back.
- **Data layers** (D-06, D-07): raw conversations stay out of Git; the index and the vectors are derived and rebuildable; the database and the index stay on a local disk. Derived data must never become the only copy of something that cannot be rebuilt.
- **API first** (D-01, D-19, D-20): every capability is reachable through the REST API under `/api/v1`; the MCP server is a thin layer over it and the UI a consumer. External helpers (the collector, the runner) talk to the container only through its API (D-02).
- **Interfaces that stay swappable** (D-25, D-26, ADR 0007): the vector store, the embeddings provider, the assistant runner's adapter, the notification sender, the transcriber. A concrete engine does not leak into Core or its callers; the embeddings model identifier is stored with each vector.
- **Layers**: Core has no ASP.NET code; controllers stay thin; the frontend reaches the API only through its data hooks.
- **Configuration**: what an operator may change comes from configuration (`MNEMARR__*` or the configuration document, ADR 0020) with a documented default in `docs/configuration.md`. Failure modes are visible (health, reason codes), never silent: the previous attempt at this product failed silently.
