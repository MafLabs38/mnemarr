using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Mnemarr.Api.V1.Collectors;
using Mnemarr.Api.V1.Security;
using Mnemarr.Core;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Configuration;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Mnemarr.Api.V1.Mcp;

/// <summary>Who calls a tool: what they may see, the name the log records, what their permissions are, where the server is, and whether it is a job.</summary>
/// <param name="Scope">The sources the caller may touch.</param>
/// <param name="Name">The name the audit log records.</param>
/// <param name="Has">Whether the caller holds a permission.</param>
/// <param name="Server">The address of this Mnemarr, as the caller reached it.</param>
/// <param name="Job">The caller is a job (the consolidation, ADR 0036) and not a person or a key: it reads, and writes notes in the memory vault only.</param>
public sealed record McpCaller(SourceScope Scope, string Name, Func<string, bool> Has, string Server = "", bool Job = false);

/// <summary>The caller of the tool being run, from the request that carries the call.</summary>
public sealed class McpCallers
{
    private readonly IHttpContextAccessor _http;
    private readonly InstallCommands _installs;

    public McpCallers(IHttpContextAccessor http, InstallCommands installs)
    {
        _http = http;
        _installs = installs;
    }

    public McpCaller Current => Of(_http.HttpContext ?? throw new McpException("There is no request behind this call."));

    public McpCaller Of(HttpContext context)
    {
        var user = context.User;
        return new McpCaller(user.Scope(), user.ActorName(), permission => user.HasClaim(MnemarrClaims.Permission, permission), _installs.Server(context.Request), user.IsJob());
    }
}

/// <summary>
/// What a tool needs, declared where it is defined, as in Portarr (ADR 0050): the permission of the role behind the key, and whether the tool writes. One filter (<see cref="McpAccess"/>) enforces it, and a tool
/// that declares nothing is denied, so that a new one cannot be forgotten. <see cref="SourceTool"/> marks the tools that look after sources: they have a switch of their own.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class McpAccessAttribute : Attribute
{
    public McpAccessAttribute(string permission)
    {
        Permission = permission;
    }

    public string Permission { get; }

    /// <summary>The tool changes something: it is offered only when the operator turned the writing tools on.</summary>
    public bool Writes { get; init; }

    /// <summary>The tool looks after sources (declare, change, forget, read again, pull): offered only when the operator turned those on as well.</summary>
    public bool SourceTool { get; init; }

    /// <summary>A job (the consolidation) may call it: the tools that change a note, never one that removes a note or looks after sources.</summary>
    public bool Job { get; init; }
}

/// <summary>
/// What an MCP call may do: the tools a caller is offered are what their permissions allow, the writing ones only if the operator turned them on; a job is offered the tools that change a note, whatever those
/// switches say (the operator turned the consolidation on). A tool that is not offered does not exist for the caller, whatever its name says. A refusal of a tool (a stale version, a read-only source) is a tool error the
/// assistant can read, not a failure of the protocol.
/// </summary>
internal static class McpAccess
{
    public static McpAccessAttribute? Declared(IReadOnlyList<object>? metadata) => metadata?.OfType<McpAccessAttribute>().FirstOrDefault();

    /// <summary>Whether the caller is offered a tool: false when it declares nothing.</summary>
    public static bool Offers(McpAccessAttribute? access, McpCaller caller, McpOptions options) =>
        access is not null
        && caller.Has(access.Permission)
        && (caller.Job
            ? !access.Writes || access.Job
            : !access.Writes || (options.WriteTools && (!access.SourceTool || options.SourceTools)));

    /// <summary>The filters that enforce it, for <c>WithRequestFilters</c>.</summary>
    public static void Configure(IMcpRequestFilterBuilder filters)
    {
        filters.AddListToolsFilter(next => async (context, cancellationToken) =>
        {
            var result = await next(context, cancellationToken);
            var (caller, options) = Of(context.Services);
            var offered = context.Server.ServerOptions.ToolCollection?
                .Where(tool => Offers(Declared(tool.Metadata), caller, options))
                .Select(tool => tool.ProtocolTool.Name)
                .ToHashSet(StringComparer.Ordinal) ?? [];
            result.Tools = [.. result.Tools.Where(tool => offered.Contains(tool.Name))];
            return result;
        });
        filters.AddCallToolFilter(next => async (context, cancellationToken) =>
        {
            var (caller, options) = Of(context.Services);
            if (context.MatchedPrimitive is { } primitive && !Offers(Declared(primitive.Metadata), caller, options))
            {
                return Failure($"There is no tool named '{primitive.Id}' for you.");
            }

            // A missing argument is told by its name, as a tool error the assistant can read (the library would only say that an error occurred).
            if ((context.MatchedPrimitive as McpServerTool)?.ProtocolTool.InputSchema is { ValueKind: JsonValueKind.Object } schema && schema.TryGetProperty("required", out var required))
            {
                var given = context.Params?.Arguments;
                var missing = required.EnumerateArray().Select(name => name.GetString()).FirstOrDefault(name => name is not null && (given is null || !given.ContainsKey(name)));
                if (missing is not null)
                {
                    return Failure($"The argument '{missing}' is required.");
                }
            }

            return await next(context, cancellationToken);
        });
    }

    private static CallToolResult Failure(string message) => new() { IsError = true, Content = [new TextContentBlock { Text = message }] };

    private static (McpCaller Caller, McpOptions Options) Of(IServiceProvider? services) =>
        (services!.GetRequiredService<McpCallers>().Current, services!.GetRequiredService<IOptions<McpOptions>>().Value);
}
