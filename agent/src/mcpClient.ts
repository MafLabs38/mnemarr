// A minimal MCP client over HTTP, for the adapters that are not a CLI (ADR 0035): the agent loop of such an adapter is its own, and Mnemarr's MCP server is the only
// thing it talks to. One JSON-RPC message per POST, answered as JSON or as an event stream with the answer in it (the Streamable HTTP transport of the official SDK that Mnemarr's server uses, ADR 0050).
// The address and the headers (the key) come from the per-process configuration file that the session manager writes, never from the model.

import { readFileSync } from 'node:fs';

import { serverName } from './policy.ts';

export interface McpTool {
  name: string;
  description: string;
  inputSchema: Record<string, unknown>;
}

export interface McpToolResult {
  isError: boolean;
  text: string;
}

export interface McpEndpoint {
  url: string;
  headers: Record<string, string>;
}

const requestTimeoutMs = 30_000;

/** The endpoint written by the session manager for one process (`mcpServers.<name>`). */
export function readEndpoint(file: string): McpEndpoint {
  const config = JSON.parse(readFileSync(file, 'utf8')) as {
    mcpServers?: Record<string, { url?: string; headers?: Record<string, string> }>;
  };
  const server = config.mcpServers?.[serverName];
  if (!server?.url) {
    throw new Error('The MCP configuration of this process has no server.');
  }
  return { url: server.url, headers: server.headers ?? {} };
}

export class McpClient {
  private nextId = 1;
  private readonly endpoint: McpEndpoint;
  private readonly fetcher: typeof fetch;

  constructor(endpoint: McpEndpoint, fetcher: typeof fetch = fetch) {
    this.endpoint = endpoint;
    this.fetcher = fetcher;
  }

  async listTools(signal?: AbortSignal): Promise<McpTool[]> {
    const result = (await this.call('tools/list', {}, signal)) as { tools?: McpTool[] };
    return (result.tools ?? []).map((tool) => ({
      name: tool.name,
      description: tool.description ?? '',
      inputSchema: tool.inputSchema ?? { type: 'object', properties: {} },
    }));
  }

  async callTool(name: string, input: unknown, signal?: AbortSignal): Promise<McpToolResult> {
    const result = (await this.call('tools/call', { name, arguments: input ?? {} }, signal)) as {
      content?: { type: string; text?: string }[];
      isError?: boolean;
    };
    const text = (result.content ?? [])
      .map((part) => (part.type === 'text' && typeof part.text === 'string' ? part.text : ''))
      .filter(Boolean)
      .join('\n');
    return { isError: result.isError === true, text };
  }

  private async call(method: string, params: unknown, signal?: AbortSignal): Promise<unknown> {
    const timeout = AbortSignal.timeout(requestTimeoutMs);
    const response = await this.fetcher(this.endpoint.url, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        Accept: 'application/json, text/event-stream',
        ...this.endpoint.headers,
      },
      body: JSON.stringify({ jsonrpc: '2.0', id: this.nextId++, method, params }),
      signal: signal ? AbortSignal.any([signal, timeout]) : timeout,
    });
    const body = await answerOf(response);
    if (!response.ok || body?.error) {
      throw new Error(body?.error?.message ?? `Mnemarr's MCP server answered ${response.status}.`);
    }
    return body?.result ?? {};
  }
}

type Answer = { result?: unknown; error?: { message?: string } } | undefined;

/**
 * The JSON-RPC answer of a response: its body when it is JSON; when it is an event stream, the first event that holds a `result` or an `error`, since a server may send notifications (progress, log) before the answer.
 */
async function answerOf(response: Response): Promise<Answer> {
  const text = await response.text().catch(() => '');
  const stream = (response.headers.get('Content-Type') ?? '').includes('text/event-stream');
  if (!stream) {
    return parse(text);
  }
  const messages = text
    .split('\n')
    .filter((line) => line.startsWith('data:'))
    .map((line) => parse(line.slice('data:'.length).trim()))
    .filter((message): message is NonNullable<Answer> => message !== undefined);
  return messages.find((message) => 'result' in message || 'error' in message);
}

function parse(json: string): Answer {
  try {
    const parsed: unknown = json ? JSON.parse(json) : undefined;
    // Only an object can be an answer: `null` or a number in an event is nothing.
    return typeof parsed === 'object' && parsed !== null ? (parsed as Answer) : undefined;
  } catch {
    return undefined;
  }
}
