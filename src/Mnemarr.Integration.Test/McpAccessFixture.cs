using Mnemarr.Api.V1.Mcp;
using Mnemarr.Core.Accounts;
using Mnemarr.Core.Configuration;

namespace Mnemarr.Integration.Test;

/// <summary>What a caller is offered of the tools (ADR 0050): the permission of the key, the two switches of the operator, the narrow rights of a job, and a tool that declares nothing.</summary>
public sealed class McpAccessFixture
{
    private static McpCaller Caller(bool job = false, params string[] permissions) => new(default!, "test", permission => permissions.Contains(permission), "http://mnemarr.example", job);

    private static McpAccessAttribute Reads => new("notes.read");

    private static McpAccessAttribute Writes => new("notes.write") { Writes = true, Job = true };

    private static McpAccessAttribute Removes => new("notes.write") { Writes = true };

    private static McpAccessAttribute Sources => new("sources.manage") { Writes = true, SourceTool = true };

    [Fact]
    public void should_deny_a_tool_that_declares_nothing_whoever_asks()
    {
        McpAccess.Offers(null, Caller(false, "notes.read", "notes.write", "sources.manage"), new McpOptions { WriteTools = true, SourceTools = true }).Should().BeFalse();
        McpAccess.Offers(null, Caller(true, "notes.read", "notes.write"), new McpOptions { WriteTools = true }).Should().BeFalse();
    }

    [Fact]
    public void should_offer_a_reading_tool_to_a_key_that_holds_its_permission_and_to_nobody_else()
    {
        McpAccess.Offers(Reads, Caller(false, "notes.read"), new McpOptions()).Should().BeTrue();
        McpAccess.Offers(Reads, Caller(false), new McpOptions()).Should().BeFalse();
    }

    [Fact]
    public void should_offer_a_writing_tool_only_when_the_operator_turned_the_writing_tools_on_and_the_key_may_write()
    {
        var mayWrite = Caller(false, "notes.write");

        McpAccess.Offers(Writes, mayWrite, new McpOptions()).Should().BeFalse("the switch is off");
        McpAccess.Offers(Writes, mayWrite, new McpOptions { WriteTools = true }).Should().BeTrue();
        McpAccess.Offers(Writes, Caller(false), new McpOptions { WriteTools = true }).Should().BeFalse("the role cannot write, whatever the switch says");
    }

    [Fact]
    public void should_offer_a_tool_that_looks_after_sources_only_with_its_own_switch_as_well()
    {
        var operatorKey = Caller(false, "sources.manage");

        McpAccess.Offers(Sources, operatorKey, new McpOptions { WriteTools = true }).Should().BeFalse("letting assistants write notes is not letting them declare or forget sources");
        McpAccess.Offers(Sources, operatorKey, new McpOptions { SourceTools = true }).Should().BeFalse("the sources switch needs the writing one");
        McpAccess.Offers(Sources, operatorKey, new McpOptions { WriteTools = true, SourceTools = true }).Should().BeTrue();
    }

    [Fact]
    public void should_offer_a_job_the_tools_that_change_a_note_whatever_the_switches_say_and_never_one_that_removes_a_note_or_looks_after_sources()
    {
        var job = Caller(true, "notes.read", "notes.write", "sources.manage");
        var switchedOff = new McpOptions();

        McpAccess.Offers(Reads, job, switchedOff).Should().BeTrue();
        McpAccess.Offers(Writes, job, switchedOff).Should().BeTrue("the operator turned the consolidation on");
        McpAccess.Offers(Removes, job, new McpOptions { WriteTools = true, SourceTools = true }).Should().BeFalse("a job never removes a note");
        McpAccess.Offers(Sources, job, new McpOptions { WriteTools = true, SourceTools = true }).Should().BeFalse("a job never looks after sources");
    }
}
