using System;
using System.IO;
using System.Text.Json;
using BMachine.UI.Services;
using BMachine.UI.ViewModels;
using Xunit;

namespace BMachine.UI.RegressionTests;

public sealed class AgentBridgeTests
{
    private static string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "bm-agent-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    [Fact]
    public void EnqueueDrainRoundTripsAllCommandsAndIgnoresPartialFile()
    {
        var dir = NewTempDir();
        try
        {
            AgentBridge.Enqueue(dir, new AgentCommand(AgentCommandKind.SetActivity, Title: "Building", Detail: "Compile", Progress: 75));
            AgentBridge.Enqueue(dir, new AgentCommand(AgentCommandKind.Toast, Title: "Agent", Body: "Tests passed"));
            AgentBridge.Enqueue(dir, new AgentCommand(AgentCommandKind.SendNote, Title: "Agent", Text: "https://example.com"));
            File.WriteAllText(Path.Combine(AgentBridge.QueueDirectory(dir), "000-inprogress.next"), "{\"cmd\":\"toast\",\"body\":\"partial\"}");

            var commands = AgentBridge.Drain(dir);

            Assert.Equal(3, commands.Count);
            Assert.Equal(AgentCommandKind.SetActivity, commands[0].Kind);
            Assert.Equal("Building", commands[0].Title);
            Assert.Equal("Compile", commands[0].Detail);
            Assert.Equal(75, commands[0].Progress);
            Assert.Equal(AgentCommandKind.Toast, commands[1].Kind);
            Assert.Equal("Tests passed", commands[1].Body);
            Assert.Equal(AgentCommandKind.SendNote, commands[2].Kind);
            Assert.Equal("https://example.com", commands[2].Text);
            Assert.Empty(AgentBridge.Drain(dir));
            Assert.True(File.Exists(Path.Combine(AgentBridge.QueueDirectory(dir), "000-inprogress.next")));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void McpProtocolListsToolsAndEnqueuesCommands()
    {
        var dir = NewTempDir();
        try
        {
            var init = AgentBridge.HandleMcpRequestLine(dir, "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}");
            Assert.NotNull(init);
            using (var doc = JsonDocument.Parse(init!))
                Assert.Equal("bmachine", doc.RootElement.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString());

            var tools = AgentBridge.HandleMcpRequestLine(dir, "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}");
            using (var doc = JsonDocument.Parse(tools!))
                Assert.Equal(4, doc.RootElement.GetProperty("result").GetProperty("tools").GetArrayLength());

            Assert.Null(AgentBridge.HandleMcpRequestLine(dir, "{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}"));

            var set = AgentBridge.HandleMcpRequestLine(dir,
                "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"tools/call\",\"params\":{\"name\":\"bmachine_set_activity\",\"arguments\":{\"title\":\"Building Release\",\"progress\":175}}}");
            using (var doc = JsonDocument.Parse(set!))
            {
                Assert.False(doc.RootElement.GetProperty("result").TryGetProperty("isError", out _));
                Assert.Contains("Building Release", doc.RootElement.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
            }

            var bad = AgentBridge.HandleMcpRequestLine(dir,
                "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"tools/call\",\"params\":{\"name\":\"bmachine_toast\",\"arguments\":{\"title\":\"Agent\"}}}");
            using (var doc = JsonDocument.Parse(bad!))
                Assert.True(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());

            var unknown = AgentBridge.HandleMcpRequestLine(dir, "{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"tools/call\",\"params\":{\"name\":\"nope\",\"arguments\":{}}}");
            using (var doc = JsonDocument.Parse(unknown!))
                Assert.True(doc.RootElement.GetProperty("result").GetProperty("isError").GetBoolean());

            var commands = AgentBridge.Drain(dir);
            var cmd = Assert.Single(commands);
            Assert.Equal(AgentCommandKind.SetActivity, cmd.Kind);
            Assert.Equal(100, cmd.Progress);
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void CliStatusToastAndNoteQueueCommands()
    {
        var dir = NewTempDir();
        try
        {
            Assert.True(AgentBridgeCli.TryRun(new[] { "agent", "status", "-t", "Building", "-d", "Compiling", "-p", "75" }, dir, out var exit));
            Assert.Equal(0, exit);
            Assert.True(AgentBridgeCli.TryRun(new[] { "agent", "status", "--clear", "-m", "Build complete" }, dir, out exit));
            Assert.Equal(0, exit);
            Assert.True(AgentBridgeCli.TryRun(new[] { "agent", "toast", "-t", "Agent", "-b", "Tests passed" }, dir, out exit));
            Assert.Equal(0, exit);
            Assert.True(AgentBridgeCli.TryRun(new[] { "agent", "note", "https://example.com", "-t", "Agent" }, dir, out exit));
            Assert.Equal(0, exit);

            var commands = AgentBridge.Drain(dir);
            Assert.Equal(4, commands.Count);
            Assert.Equal(AgentCommandKind.SetActivity, commands[0].Kind);
            Assert.Equal("Compiling", commands[0].Detail);
            Assert.Equal(75, commands[0].Progress);
            Assert.Equal(AgentCommandKind.ClearActivity, commands[1].Kind);
            Assert.Equal("Build complete", commands[1].Message);
            Assert.Equal(AgentCommandKind.Toast, commands[2].Kind);
            Assert.Equal("Tests passed", commands[2].Body);
            Assert.Equal(AgentCommandKind.SendNote, commands[3].Kind);
            Assert.Equal("https://example.com", commands[3].Text);

            Assert.True(AgentBridgeCli.TryRun(new[] { "agent", "status" }, dir, out exit));
            Assert.Equal(2, exit);
            Assert.False(AgentBridgeCli.TryRun(new[] { "--version" }, dir, out _));
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    [Fact]
    public void AgentActivityShowsInIdlePillAndHoldsAutoHide()
    {
        var vm = new DynamicIslandViewModel();
        vm.UpdateClock(new DateTime(2026, 12, 27, 12, 34, 0));
        Assert.Equal("12:34", vm.PillPrimaryText);

        vm.SetAgentActivity("Building", "Compile", 75);
        Assert.True(vm.HasAgentActivity);
        Assert.Equal("Building", vm.PillPrimaryText);
        Assert.Equal("Compile · 75%", vm.PillSecondaryText);
        vm.PointerExited(DateTime.Now);
        Assert.Null(vm.IdleDeadline);

        vm.ClearAgentActivity();
        Assert.False(vm.HasAgentActivity);
        Assert.Equal("12:34", vm.PillPrimaryText);

        vm.ShowAgentToast("AI Agent", "Build complete", durationMs: 60_000);
        Assert.Equal("AI Agent", vm.PillPrimaryText);
        Assert.Equal("Build complete", vm.PillSecondaryText);
        Assert.True(vm.HasAgentToast);
    }

    [Fact]
    public void FullscreenDetectorAndRecentFileFilterKeepSafeDefaults()
    {
        Assert.True(IslandFullscreenDetector.IsShellOverlayClass("Shell_TrayWnd"));
        Assert.True(IslandFullscreenDetector.IsShellOverlayClass("Progman"));
        Assert.False(IslandFullscreenDetector.IsShellOverlayClass("Chrome_WidgetWin_1"));
        Assert.False(IslandFullscreenDetector.IsFullscreenAppActive(IntPtr.Zero));
        Assert.True(IslandFullscreenDetector.IsShellOverlayClass("XamlExplorerHostIslandWindow"));

        Assert.True(IslandRecentFiles.ShouldInclude("report.pdf"));
        Assert.False(IslandRecentFiles.ShouldInclude("installer.exe.crdownload"));
        Assert.False(IslandRecentFiles.ShouldInclude("video.mp4.PART"));
        Assert.False(IslandRecentFiles.ShouldInclude(""));
    }
}
