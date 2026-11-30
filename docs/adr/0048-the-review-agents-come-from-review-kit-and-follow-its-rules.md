# 0048 — The review agents come from review-kit and follow its rules

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-11-30
- **Spec**: D-69; refines D-23 (D-32 holds, carried by the kit) ([0008](0008-same-quality-chain-as-portarr.md)); changes how point 2 of [0014](0014-the-agent-merges-technical-pull-requests.md) is read

## Context

The four review agents of this repository and its review workflow were copies of the organisation's template, each project's drifting from the others (this one had been hardened on its own, D-32). The agents' instructions had no shared scale (blocker, major, critical, high, "remove", "fix"), set no limit to a report and no limit to the rounds: in the sister projects a pull request took eleven rounds, each finding a new, more contrived hole, and form was rated major. The maintainer asked for reviews that stay strict on what matters without perfectionism on the rest, and for one place to change them for every project (2026-11-30). The organisation now holds that place: `MafLabs38/review-kit`, a public repository versioned by tags.

## Decision

1. **The agents, their rules and the action that runs them come from `MafLabs38/review-kit`**, at the commit that `.github/workflows/ai-review.yml` pins. Dependabot (`github-actions`) proposes the next version. Every report says which commit of the kit wrote it.
2. **Five agents, not four**: tests, quality, security, architecture, and **spec** (the documentation against the code, in both directions). They run when a pull request is opened or marked ready, and again when the `ai-review` label is added; a pull request labelled `skip-quality` is not reviewed.
3. **The rules of the kit bind the agents**: three levels (*blocking* only with a realistic scenario that the agent tried to refute against the threat model and the existing controls; *to fix*; *nit*); form is never more than a nit; at most five findings; a later round reviews what changed since the agent's last report.
4. **The project holds what is its own**: [`docs/THREAT-MODEL.md`](../THREAT-MODEL.md) (what is protected, from whom, what is out of scope, which barriers hold; the maintainer's) and its notes for each agent in `.claude/review/`. The rules of the kit win over the notes.
5. **Two rounds, then stop** (the `review-triage` skill of the kit). The author fixes what is blocking and decides the rest; a blocking finding that the author would not fix is the maintainer's, told in plain words in the chat. Point 2 of ADR 0014 is read on these levels: the agent's own merge needs no blocking finding left open and an architecture verdict of yes.
6. **The trust anchor of ADR 0014 (point 4A) includes the kit**: `docs/THREAT-MODEL.md`, `.claude/**` (already there) and the commit of review-kit that the workflow pins. A Dependabot bump of that commit is merged by the maintainer, unlike the version-only bump of another pinned action (point 4C): it changes what the review checks and what receives the Claude token.

## Consequences

- `.claude/agents/` leaves this repository; the agents and the `review-triage` skill are installed on the developer's machine by the kit (`scripts/install-local.sh`), and the `review-vertical` skill checks that the installed version is the pinned one.
- **D-32 holds, carried by the kit.** Since review-kit v1.1.0 the kit's actions keep this repository's trust boundary for every project: the model job has no write permission, no shell and no write tool (its report is its final message), its subprocesses are isolated from the secrets, a committed link that leaves the checkout stops it, the places a process keeps what must not be read are denied; a second job with no model withholds a report that looks like it carries a secret and edits only a comment of the Actions bot. Forks still get no secret, and same-repository branch authors are trusted with the secrets, as before.
- Mnemarr has no register of review decisions (the kit's `review-decisions` workflow and `docs/review-decisions/`): the answers stay in the *Review* section of each pull request. Adding the register is a separate decision.
- What the review checks now depends on a second repository: only the maintainer merges into its `main`, and this repository moves to a new version only through a pull request that the maintainer merges.
