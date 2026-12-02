import assert from 'node:assert/strict';
import { test } from 'node:test';

import { McpClient } from '../src/mcpClient.ts';

function client(respond: (body: { method: string }) => { status?: number; body: unknown } | Error) {
  const seen: { headers: Record<string, string>; body: { method: string } }[] = [];
  const fetcher = ((_url: string, init: RequestInit) => {
    const body = JSON.parse(String(init.body)) as { method: string };
    seen.push({ headers: init.headers as Record<string, string>, body });
    const answer = respond(body);
    if (answer instanceof Error) {
      return Promise.reject(answer);
    }
    return Promise.resolve(new Response(JSON.stringify(answer.body), { status: answer.status ?? 200 }));
  }) as unknown as typeof fetch;
  return {
    mcp: new McpClient({ url: 'http://mnemarr.example/mcp', headers: { 'X-Api-Key': 'mnc_x' } }, fetcher),
    seen,
  };
}

test('the tools are listed with the key of the person', async () => {
  const { mcp, seen } = client(() => ({
    body: { result: { tools: [{ name: 'search', description: 'Searches', inputSchema: { type: 'object' } }] } },
  }));

  const tools = await mcp.listTools();

  assert.deepEqual(
    tools.map((tool) => tool.name),
    ['search'],
  );
  assert.equal(seen[0].headers['X-Api-Key'], 'mnc_x');
});

test('an answer that comes as an event stream is read as well, and the client says that it accepts both', async () => {
  const seen: Record<string, string>[] = [];
  const fetcher = ((_url: string, init: RequestInit) => {
    seen.push(init.headers as Record<string, string>);
    const event = JSON.stringify({ jsonrpc: '2.0', id: 1, result: { tools: [{ name: 'search', inputSchema: {} }] } });
    return Promise.resolve(
      new Response(`event: message\ndata: ${event}\n\n`, { headers: { 'Content-Type': 'text/event-stream' } }),
    );
  }) as unknown as typeof fetch;

  const tools = await new McpClient({ url: 'http://mnemarr.example/mcp', headers: {} }, fetcher).listTools();

  assert.deepEqual(
    tools.map((tool) => tool.name),
    ['search'],
  );
  assert.equal(seen[0].Accept, 'application/json, text/event-stream');
});

function stream(events: string[], status = 200) {
  const fetcher = (() =>
    Promise.resolve(
      new Response(events.join(''), { status, headers: { 'Content-Type': 'text/event-stream' } }),
    )) as unknown as typeof fetch;
  return new McpClient({ url: 'http://mnemarr.example/mcp', headers: {} }, fetcher);
}

const event = (message: unknown) => `event: message\ndata: ${JSON.stringify(message)}\n\n`;

test('an event stream that carries a notification before the answer is read to its answer', async () => {
  const mcp = stream([
    event({ jsonrpc: '2.0', method: 'notifications/progress', params: { progress: 1 } }),
    event({ jsonrpc: '2.0', id: 1, result: { tools: [{ name: 'search', inputSchema: {} }] } }),
  ]);

  assert.deepEqual(
    (await mcp.listTools()).map((tool) => tool.name),
    ['search'],
  );
});

test('an error of the protocol inside an event stream is an exception, as it is in a JSON body', async () => {
  const mcp = stream([event({ jsonrpc: '2.0', id: 1, error: { code: -32601, message: 'Method not found' } })]);

  await assert.rejects(mcp.listTools(), /Method not found/);
});

test('a refusal with an event-stream body is an exception that says the status', async () => {
  await assert.rejects(stream(['event: message\ndata: not json\n\n'], 401).callTool('search', {}), /401/);
});

test('an event stream with no answer in it is no tools, not a crash', async () => {
  assert.deepEqual(
    await stream([': a comment only\n\n', 'data: \n\n', 'data: null\n\n', 'data: 1\n\n']).listTools(),
    [],
  );
});

test('a tool that failed is a result the model reads, not an exception', async () => {
  const { mcp } = client(() => ({
    body: { result: { isError: true, content: [{ type: 'text', text: 'No such source.' }] } },
  }));

  assert.deepEqual(await mcp.callTool('index_source', { source: 'x' }), { isError: true, text: 'No such source.' });
});

test('a refusal of the server and a network failure are exceptions', async () => {
  await assert.rejects(client(() => ({ status: 401, body: {} })).mcp.callTool('search', {}));
  await assert.rejects(
    client(() => ({ body: { error: { message: 'Method not found' } } })).mcp.listTools(),
    /Method not found/,
  );
  await assert.rejects(client(() => new TypeError('fetch failed')).mcp.callTool('search', {}), /fetch failed/);
});
