# Mnemarr: notes for the test reviewer

- The strategy, the levels and the gates are in `docs/TESTING.md`: backend classes `ClassUnderTestFixture`, methods `should_<result>_when_<condition>`, integration tests tagged `Category=Integration`; `FakeTimeProvider`, never a real sleep; no test depends on the network or on another's order.
- **Access is a matrix** (`AccessFixture`): who is let in, with what, who is refused; a test lists the anonymous endpoints. A new endpoint or permission appears there.
- **Masking of secrets** is proved by one file of samples run by both the collector and the server (D-44): a new rule goes into that file, not into one side only.
- The collector is tested on Windows and Linux; end-to-end selectors use roles and visible text, in Chromium and Firefox.
- The tests of the search by meaning with the real model are skipped without its files and run in CI: a change to the search is proved there.
- Tests never contain real infrastructure values or real memory content.
