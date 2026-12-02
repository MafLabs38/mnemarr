using System.ComponentModel;
using Mnemarr.Api.V1.Collectors;
using Mnemarr.Core;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Collectors;
using ModelContextProtocol.Server;

namespace Mnemarr.Api.V1.Mcp;

/// <summary>
/// The tool that asks for a machine to join Mnemarr (ADR 0035, ADR 0050): a request that a person who manages the collectors approves in the interface. It changes nothing by itself, so it is offered with the reading tools.
/// The names of the arguments are the contract of the tool since the first version.
/// </summary>
[McpServerToolType]
public sealed class CollectorTools
{
    private readonly EnrolmentService _enrolments;
    private readonly InstallCommands _installs;
    private readonly McpCallers _callers;

    public CollectorTools(EnrolmentService enrolments, InstallCommands installs, McpCallers callers)
    {
        _enrolments = enrolments;
        _installs = installs;
        _callers = callers;
    }

    [McpServerTool(Name = "request_collector_enrolment", Title = "Ask for a machine to join", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [McpAccess(Permissions.CollectorsRequest)]
    [Description("Asks for a machine to join Mnemarr, so that its conversations are collected. It returns a one-time code and the command to run on that machine; the code works only after a person who manages the collectors has approved the request in Mnemarr (the Machines page), and then for 15 minutes. Nothing is run on the machine by Mnemarr.")]
    public object RequestCollectorEnrolment(
        [Description("The name of the machine: letters, digits, dots, hyphens, underscores; the key it is given is bound to it.")] string machine,
        [Description("always-on for a server that runs all the time, intermittent for a workstation that sleeps (default).")] string? kind = null)
    {
        var caller = _callers.Current;
        return NoteTools.Reject(() =>
        {
            var machineKind = MachineKind.Intermittent;
            if (kind is { } named && !MachineKinds.TryParse(named, out machineKind))
            {
                throw new RejectedException(Problem.Invalid, "The kind of a machine is always-on or intermittent.");
            }

            var created = _enrolments.Request(machine, machineKind, approveNow: false, caller.Name);
            var server = string.IsNullOrEmpty(caller.Server) ? "<the address of Mnemarr>" : caller.Server;
            var install = _installs.For(server, created.Code, machine);
            return (object)new
            {
                requestId = created.Enrolment.Id,
                machine,
                kind = MachineKinds.Name(machineKind),
                state = "pending",
                code = created.Code,
                install = install.Commands.Select(command => new { system = command.System, label = command.Label, command = command.Command }),
                insecure = install.Insecure,
                joinOnly = EnrolCommand.For(server, created.Code, machine, install.Insecure),
                next = "A person who manages the collectors must approve this request in Mnemarr (the Machines page). Then run the install line for the system of the machine, in a terminal of that machine, as the user whose conversations it will read: it downloads the program from Mnemarr, checks it, and joins the machine. The code works for 15 minutes and once. Tell the person which machine and which code. If insecure is true, this Mnemarr is served without HTTPS: say so to the person.",
            };
        });
    }
}
