import assert from 'node:assert/strict';
import { test } from 'node:test';

import { classify, jobMayCall, knownReadTools, shortToolName } from '../src/policy.ts';

test('every tool that is allowed on the command line is a read for the policy too', () => {
  for (const tool of knownReadTools) {
    assert.equal(classify(tool), 'read', tool);
  }
});

test('reads are told by their names; every other Mnemarr tool waits for the person', () => {
  for (const tool of ['search', 'get_status', 'list_sources', 'find_notes', 'read_note']) {
    assert.equal(classify(`mcp__mnemarr__${tool}`), 'read', tool);
  }
  for (const tool of [
    'create_note',
    'update_note',
    'delete_note',
    'create_source',
    'delete_source',
    'index_source',
    'sync_source',
    'request_collector_enrolment',
    'searching',
  ]) {
    assert.equal(classify(`mcp__mnemarr__${tool}`), 'write', tool);
  }
});

test('the tools that change an idea run without a card, and the ones that remove something still wait for the person', () => {
  for (const tool of ['create_idea', 'update_idea', 'write_idea_file']) {
    assert.equal(classify(`mcp__mnemarr__${tool}`), 'idea', tool);
  }
  for (const tool of ['delete_idea', 'delete_idea_file']) {
    assert.equal(classify(`mcp__mnemarr__${tool}`), 'write', tool);
  }
  for (const tool of ['list_ideas', 'get_idea']) {
    assert.equal(classify(`mcp__mnemarr__${tool}`), 'read', tool);
  }
});

test('anything that is not a tool of Mnemarr is forbidden, whatever its name looks like', () => {
  for (const tool of [
    'Bash',
    'Read',
    'mcp__other__search',
    'mcp__mnemarr__',
    'mcp__mnemarr__Search',
    'mcp__mnemarr__../list_notes',
    'mcp__mnemarr__list_notes ',
  ]) {
    assert.equal(classify(tool), 'forbidden', tool);
  }
});

test('people see the short name of a tool', () => {
  assert.equal(shortToolName('mcp__mnemarr__create_note'), 'create_note');
  assert.equal(shortToolName('Bash'), 'Bash');
});

test('an unattended job may read, and change notes (not remove them), and nothing else', () => {
  for (const tool of [
    'search',
    'read_note',
    'list_notes',
    'create_note',
    'update_note',
    'append_to_note',
    'rename_note',
  ]) {
    assert.equal(jobMayCall(`mcp__mnemarr__${tool}`), true, tool);
  }
  for (const tool of ['delete_note', 'create_source', 'delete_source', 'sync_source', 'request_collector_enrolment']) {
    assert.equal(jobMayCall(`mcp__mnemarr__${tool}`), false, tool);
  }
  for (const tool of ['Bash', 'Write', 'mcp__other__create_note']) {
    assert.equal(jobMayCall(tool), false, tool);
  }
});
