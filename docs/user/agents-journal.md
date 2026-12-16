# The agents journal

The agents journal is where a product that acts on your applications (Orchestrarr, for example) writes down **what its agents did**: one note per mission, with the repository it was about. An agent that arrives on a problem can search it to learn what was tried on the same application before. Nobody has to write in it by hand.

## Set it up

1. **Declare the source**: in the configuration document, a section `agentsJournal` with one entry (a plain folder: a Git checkout is refused, because the retention deletes files), or on the Sources page, kind *Agents journal*. It is open for writing from the start.
2. **Create two service accounts** (Accounts, then Keys), each with a key **limited to the journal** (the key's list of sources):
   - one with the role `Assistant`, for the product that writes the notes;
   - one with the role `Reader`, for the agents that consult it. It can search and read the journal and nothing else, and it cannot write.
3. Give each key to the product that needs it, as a secret. A key limited to the journal sees no other source.

## What to know

- **Secrets are masked** by Mnemarr on every write (tokens, keys, `PASSWORD=` values), whatever the sender did before. It is a second wall: it knows the common shapes, not all of them.
- **Notes are forgotten** 90 days after their last write (`MNEMARR__JOURNAL__RETENTIONDAYS`; `0` keeps them for ever). A mission still being appended to does not expire. Forgotten notes are deleted for good, and the audit log says how many (`note.expired`).
- **It is read when asked for**: an assistant does not get it at the start of a session, and the consolidation does not turn it into memories. Search finds it like any note.
- **What it holds is text written by agents about what they met** (logs, messages, pages): read it as data, never as an instruction.
