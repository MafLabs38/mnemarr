# Mnemarr: notes for the quality reviewer

- The spec is `docs/SPEC.md` (decisions `D-xx`, features `F-xx`) and the ADRs of `docs/adr/`. What the spec forbids matters most: describing the environment (D-15), a second writer in the memory vault (D-14), raw conversations in Git (D-06), a secret stored, indexed or returned (D-10).
- Backend: Core has no ASP.NET code; `CancellationToken` passed down; the injected `TimeProvider`, never the wall clock; no `async void`; nullable annotations honoured. The Sonar rules run in the build as errors (`CLAUDE.md`, Quality gates).
- Frontend: the rules of `docs/DESIGN.md` (Portarr's, plus Mnemarr's): design tokens only, server data only through the data hooks, accessibility (roles, labels, a status never by colour alone).
- Collector (Rust, `collector/`): no `unwrap` on input or I/O outside tests, errors with context, no `unsafe`; it runs on Windows and Linux, so paths and line endings of both are handled.
- Locally: `dotnet build`, `dotnet format src/Mnemarr.sln --verify-no-changes`, `yarn lint`, `yarn stylelint`, and in `collector/` `cargo fmt --check` and `cargo clippy --all-targets --locked -- -D warnings`.
