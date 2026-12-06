using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Mnemarr.Core.Configuration;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Mnemarr.Api.V1.Mcp;

/// <summary>
/// The MCP server (F-MCP-01, ADR 0050): the official SDK of the protocol, as in Portarr, over the Streamable HTTP transport without a session (every request stands alone: the server keeps nothing between two). An
/// assistant connects with the API key of a service account (<c>X-Api-Key</c>); what it sees and does is what that key may, as for the REST API.
/// </summary>
public static class McpServiceCollectionExtensions
{
    /// <summary>Where the MCP endpoint is mapped.</summary>
    public const string Path = "/mcp";

    /// <summary>The most a request to the endpoint may carry: what the hand-written controller allowed, and the only bound on the text of a note written through a tool.</summary>
    public const int MaxRequestBytes = 4 * 1024 * 1024;

    public const string Instructions =
        "Mnemarr is long-term memory made of Markdown notes. Start with list_sources, then search or read; write only where a source says it is writable. The sources have a kind: Memory holds consolidated notes (what was decided and learned, per application, short, with the conversations they came from), Conversations holds what assistants said (the raw record, long; read it in windows with read_note offset, tail or around), Knowledge holds the operator's own notes, Ideas holds the incubator (one folder per idea, with its card and files; use list_ideas and get_idea, and create or update an idea there rather than writing its notes by hand). To learn what was decided or where a project stands, search the Memory source first (search with that source), then go down to the Conversations for a detail or to check a note. Mnemarr remembers the reasons and the history; it does not describe the infrastructure as it is today. For the current machines, addresses, versions and deployments, ask Portarr (its MCP server) when it is available, and treat any address or list of machines found in a note as possibly out of date.";

    /// <summary>
    /// The tool types of the server: every tool is declared with its access (<see cref="McpAccessAttribute"/>). They are registered here, one by one (<c>ToolsSetup</c>), and not found by the library's own discovery, so that
    /// each is built with the options that give its answers their shape; the <c>[McpServerToolType]</c> on a type only says what it is.
    /// </summary>
    public static readonly Type[] ToolTypes = [typeof(NoteTools), typeof(SourceTools), typeof(CollectorTools), typeof(IdeaTools), typeof(ConflictTools)];

    /// <summary>Every tool carries every field of its answer, null or not, as the first version did.</summary>
    internal static JsonSerializerOptions ResponseJson { get; } = new(McpJsonUtilities.DefaultOptions) { DefaultIgnoreCondition = JsonIgnoreCondition.Never };

    public static IServiceCollection AddMnemarrMcp(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<McpCallers>();
        services.AddSingleton<NoteTools>();
        services.AddSingleton<SourceTools>();
        services.AddSingleton<CollectorTools>();
        services.AddSingleton<IdeaTools>();
        services.AddSingleton<ConflictTools>();
        services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation { Name = "mnemarr", Title = "Mnemarr", Version = typeof(McpServiceCollectionExtensions).Assembly.GetName().Version?.ToString(3) ?? "1" };
                options.ServerInstructions = Instructions;
            })
            .WithHttpTransport(options => options.Stateless = true)
            .WithRequestFilters(McpAccess.Configure);

        // The tools are built here, on the singleton instances, with the options that give them their answers' shape.
        services.AddSingleton<IConfigureOptions<McpServerOptions>>(provider => new ToolsSetup(provider));
        return services;
    }

    /// <summary>
    /// Maps the endpoint: it takes a key, a session or, when OAuth is on, a token, as the policy says, and what each tool may do is decided per tool (<see cref="McpAccess"/>).
    /// </summary>
    public static IEndpointConventionBuilder MapMnemarrMcp(this IEndpointRouteBuilder app, string policy) =>
        app.MapMcp(Path).RequireAuthorization(policy).WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(MaxRequestBytes));

    internal static McpServerToolCreateOptions ToolOptions(IServiceProvider services) => new() { Services = services, SerializerOptions = ResponseJson };

    private sealed class ToolsSetup : IConfigureOptions<McpServerOptions>
    {
        private readonly IServiceProvider _provider;

        public ToolsSetup(IServiceProvider provider)
        {
            _provider = provider;
        }

        public void Configure(McpServerOptions options)
        {
            options.ToolCollection ??= [];
            foreach (var type in ToolTypes)
            {
                var target = _provider.GetRequiredService(type);
                foreach (var method in type.GetMethods().Where(method => method.GetCustomAttribute<McpServerToolAttribute>() is not null))
                {
                    options.ToolCollection.Add(McpServerTool.Create(method, target, ToolOptions(_provider)));
                }
            }
        }
    }
}
