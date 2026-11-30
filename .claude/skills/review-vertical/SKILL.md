---
name: review-vertical
description: Run the five review agents of review-kit (tests, quality, spec, security, architecture) on the current branch before opening or updating a vertical PR, then triage their findings with review-triage.
---

# Review a vertical before its PR

1. Base: `develop` (or the given base). Make sure the branch is committed and the local gates of `CLAUDE.md` are green.
2. Launch the five agents of review-kit, **two at a time**, each with the base and the branch name: `test-reviewer`, `quality-reviewer`, `spec-reviewer`, `security-reviewer`, `architecture-reviewer`. They are installed at the user level by review-kit (`scripts/install-local.sh`; [ADR 0048](../../../docs/adr/0048-the-review-agents-come-from-review-kit-and-follow-its-rules.md)): first check that `~/.claude/review-kit.version` is the version that `.github/workflows/ai-review.yml` pins, and install that version if not, so that the local round runs the rules of CI. They follow the kit's rules (three levels, at most five findings, a scenario they tried to refute for anything blocking) and read `docs/THREAT-MODEL.md` and `.claude/review/<agent>.md`.
3. **Triage** with the `review-triage` skill of review-kit: three levels, **blocking** / **to fix** / **nit**. Fix what is blocking; decide the rest yourself (fix it or decline it in one line); nits are free to ignore. **Two rounds, then stop.** A blocking finding you would not fix is the maintainer's: tell them in plain words in the chat. An architecture verdict of "no" is blocking.
4. Add a **Review** section to the PR description: per agent, what was fixed and what was declined, with the reason in one line.
