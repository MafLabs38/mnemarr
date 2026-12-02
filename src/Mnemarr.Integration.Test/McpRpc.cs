using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Mnemarr.Integration.Test;

/// <summary>What an MCP client does over HTTP: one JSON-RPC message per POST, accepting what the transport answers (a JSON body or an event stream with the answer in it), and the answer as a JSON node.</summary>
internal static class McpRpc
{
    internal static async Task<HttpResponseMessage> PostAsync(HttpClient client, object message, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = JsonContent.Create(message) };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary>A raw body to the endpoint, accepting what the transport answers.</summary>
    internal static async Task<HttpResponseMessage> PostRawAsync(HttpClient client, HttpContent content, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = content };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary>The JSON-RPC answer in a response: its body when it is JSON, the data of its event when it is a stream.</summary>
    internal static async Task<JsonNode> ReadAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
        {
            text = string.Join('\n', text.Split('\n').Where(line => line.StartsWith("data:", StringComparison.Ordinal)).Select(line => line[5..].Trim()));
        }

        return JsonNode.Parse(text)!;
    }

    internal static async Task<JsonNode> CallAsync(HttpClient client, string method, object? parameters, int id, CancellationToken cancellationToken)
    {
        using var response = await PostAsync(client, new { jsonrpc = "2.0", id, method, @params = parameters }, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.Should().Be(System.Net.HttpStatusCode.OK, $"the answer to {method} was: {text}");
        return await ReadAsync(response, cancellationToken);
    }
}
