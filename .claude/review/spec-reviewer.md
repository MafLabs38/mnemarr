# Mnemarr: notes for the spec reviewer

- **`SECURITY.md` is a safety document**: its "True today" list must hold in the code. A claim there that is now false (an anonymous path, a permission, a limit, a masking rule) is what matters most; what is decided but not built belongs to its "target model" part.
- The README is the entry point (its tables of documents and its "What is in the repository"); `docs/configuration.md` lists every setting with its default; `docs/network.md` lists what may be published outside the single sign-on (three paths, D-67); `docs/collector.md` and `docs/user/` say what a person does on their computer.
- A structural decision needs its ADR in `docs/adr/`, its row in the index `docs/adr/README.md` and its `D-xx` row in `docs/SPEC.md` (rule 10 of `CLAUDE.md`). An accepted ADR is never edited to change its decision: a new one supersedes it, and the superseded row says so (the markers ✅ 🟡 ❓ ♻️ of the legend).
- A decision or a vertical adds a line to the changelog of `docs/SPEC.md` (§9); a question answered changes its row in §7.
- English only; no real infrastructure value nor real memory content (rules 1 and 2).
