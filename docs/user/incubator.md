# Keep your ideas in the incubator

The incubator is where an idea lives from the day it crosses your mind to the day it is built or let go. An idea is a folder with a short **card**, and whatever grows around it: a draft specification, questions, research. One page shows all of them at a glance.

## Set it up

1. Make a folder for your ideas. A Git repository is best: every change, yours or an assistant's, can then be taken back.
2. Declare it as a source of kind **Ideas** (Sources page, or the `ideas` section of the [configuration document](../configuration.md)). There is at most one, and it is open for writing from the start.
3. The **Incubator** entry of the menu now lists its ideas.

## What an idea looks like

```markdown
---
title: Avalanche simulator
pitch: A snowpack that falls, settles and slides, in the browser.
theme: Simulation and 3D
status: in-progress
next: Validate the terrain, then make the snow fall in layers.
created: 2026-09-25
updated: 2026-12-02
links: [ "https://example.org/avalanche-lab" ]
---
The summary: the text before the first heading. The list shows its first 400 characters.

## History
- 2026-12-02: ready → in-progress
```

- **Status** follows the life of the idea: `idea`, `exploring`, `ready`, `in-progress`, `paused` (reachable from anywhere), `done` and `dropped`. The last two take the idea out of the list without deleting it: tick *Show done and dropped* to see it again, and it stays searchable.
- **Theme** is free text. The page offers the ones you already used.
- Every change of status adds a dated line to the **History** by itself.
- Any other Markdown file in the folder belongs to the idea (`spec.md`, `questions.md`…): open it from the idea's page, in the notes reader.

## The page

- Ideas are grouped by theme, or by status with the switch. **Hover a line** to read its summary; on a phone, press the **+** button of the line.
- Open an idea to change its card, move it to another status with one button, read its history and its files, or delete it (which removes the folder; to keep an idea, move it to *done* or *dropped* instead).
- If someone else changed the card while you were editing it, the page says so instead of overwriting it.

## By voice, in the chat

The chat of Mnemarr keeps your ideas for you. Open it (on a phone too, with the microphone: [dictation](../chat.md)), and say *put this idea in the incubator: …* or just talk about an idea you already have: the chat looks for it, creates it or completes it, and tells you in one line what it wrote. **It does not ask for your approval for that** (an idea can be taken back: a Git vault keeps every version, a plain folder keeps what is removed in a hidden trash). Removing an idea, or one of its files, still waits for you. Say "leave it" when you are only mentioning an idea and do not want it recorded.

## From an assistant

Where the MCP tools are connected ([Connect Claude](connect-claude.md)), an assistant reads ideas with `list_ideas` and `get_idea`, and, when your Mnemarr allows writing tools, creates and changes them with `create_idea`, `update_idea`, `write_idea_file`, `delete_idea_file` and `delete_idea`. Say "put this idea in the incubator: …" and it appears on the page. The consolidation never writes in the ideas vault.
