# 0057 — The pipeline waits for nothing it does not need

- **Status**: proposed (accepted when the pull request that carries it is merged)
- **Date**: 2026-12-22
- **Spec**: D-77

## Context

A pull request took 10.6 minutes, a push to `develop` 21 and a push to `main` 17, and a change goes through the three (and the release pull request, which runs the pipeline too). Measured on the last runs:

- The tests waited for the lint (2 minutes), and the end-to-end test for the tests (4 more): a chain of 10 minutes of jobs that need nothing of each other.
- On `develop`, writing the layer cache of the two images (`mode=max`: every layer of every stage) took 3 to 4 minutes each, 7 of the 11 minutes of the `image` job. On `main`, where a release reads and writes no cache, the three images take 5 minutes in all.
- The collector and its installer, on Windows, took 7 to 9 minutes of every pull request, whatever the pull request changed.

## Decision

1. **The tests and the end-to-end test start at once**: the lint, the tests and the end-to-end test no longer wait for one another. Every gate stays, and the release and the image still wait for all of them.
2. **The layer cache of the images keeps the layers of the final image only** (`mode=min`). A release still reads and writes no cache.
3. **On a pull request into `develop`, the collector and the installer are checked only when their files change** (`collector/`, `tools/installer/`, the pipeline). A push, a run by hand and a pull request into `main` check them all, so a release is never made without them.

## Alternatives considered

- **Cache the Rust build.** The collector is what machines install: a cache written by an earlier job is what the release rules keep out of the release.
- **Skip on `main` what the release pull request already checked.** The same code is tested three times; that is the next saving, and a change of what decides a release.

## Consequences

- A pull request that breaks the collector through a change outside its files (the contract with the server, say) is seen at the push to `develop`, not on the pull request.
- A pull request that touches neither takes about 6 minutes instead of 11.
