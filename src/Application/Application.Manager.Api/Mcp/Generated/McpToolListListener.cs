using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Generated;

/// <summary>
/// How a client of this stateless server learns that its tool list changed (docs/MCP.md, "The list changes with the config"): the <c>subscriptions/listen</c>
/// request of the MCP 2026-07-28 revision (SEP-2575). The server keeps no session, so it has no channel of its own to push on; a listen request is a POST
/// the client holds open, and its answer stream is that channel for as long as it lasts. This handler acknowledges <c>toolsListChanged</c> (nothing else), then
/// sends <c>notifications/tools/list_changed</c> each time the tools that very key may see change: a new revision of the config that leaves its list as it was
/// says nothing, and a key that is not the owner's is never told about an owner-only tool. It works on any number of managers, each watching the shared
/// revision. A key revoked or expired meanwhile ends the stream. Clients of the older initialize handshake are not offered it (the SDK only advertises
/// <c>tools.listChanged</c> where it can deliver it) and list the tools again when they need them, as before.
/// </summary>
public static class McpToolListListener
{
    /// <summary>How often a quiet stream checks that its key still works.</summary>
    public static readonly TimeSpan KeyCheckEvery = TimeSpan.FromSeconds(30);

    /// <summary>The server's <c>subscriptions/listen</c> handler (<c>WithSubscriptionsListenHandler</c>).</summary>
    public static async ValueTask<EmptyResult> ListenHandler(RequestContext<SubscriptionsListenRequestParams> context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var caller = McpCaller.Of(context.Services);
        var registry = context.Services?.GetService<McpGeneratedTools>();
        var keys = context.Services?.GetService<McpKeys>();
        var time = context.Services?.GetService<TimeProvider>() ?? TimeProvider.System;
        var tools = context.Params?.Notifications?.ToolsListChanged == true && caller is not null && registry is not null;
        var granted = new SubscriptionsListenNotifications();
        if (tools) granted.ToolsListChanged = true;
        await SendAsync(context, NotificationMethods.SubscriptionsAcknowledgedNotification,
            JsonSerializer.SerializeToNode(new SubscriptionsAcknowledgedNotificationParams { Notifications = granted }, McpJsonUtilities.DefaultOptions), cancellationToken);
        // Nothing asked for is offered (prompts, resources): the stream ends at once, so the client does not wait on it.
        if (!tools) return new EmptyResult();

        var changed = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
        void OnChanged(object? sender, EventArgs e) => changed.Writer.TryWrite(true);
        registry!.Changed += OnChanged;
        try
        {
            var seen = Fingerprint(registry, caller!);
            while (!cancellationToken.IsCancellationRequested)
            {
                await WaitAsync(changed.Reader, time, cancellationToken);
                if (cancellationToken.IsCancellationRequested) break;
                if (keys is not null && !keys.StillWorks(caller!)) break;
                var now = Fingerprint(registry, caller!);
                if (now == seen) continue;
                seen = now;
                await SendAsync(context, NotificationMethods.ToolListChangedNotification, new JsonObject(), cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        finally
        {
            registry.Changed -= OnChanged;
        }
        return new EmptyResult();
    }

    /// <summary>Waits for a change, or for <see cref="KeyCheckEvery"/> to pass, whichever comes first.</summary>
    private static async Task WaitAsync(ChannelReader<bool> changes, TimeProvider time, CancellationToken cancellationToken)
    {
        using var quiet = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var change = changes.WaitToReadAsync(quiet.Token).AsTask();
        var check = Task.Delay(KeyCheckEvery, time, quiet.Token);
        await Task.WhenAny(change, check);
        await quiet.CancelAsync();
        while (changes.TryRead(out _))
        {
        }
    }

    /// <summary>What the key sees of the generated tools, as text: names, descriptions and inputs. The attribute tools do not change while the server runs.</summary>
    private static string Fingerprint(McpGeneratedTools registry, McpAccess caller)
    {
        var text = new StringBuilder();
        foreach (var (_, tool) in registry.Visible(caller))
            text.Append(tool.Name).Append('\n').Append(tool.Description).Append('\n').Append(tool.InputSchema.GetRawText()).Append('\n').Append(tool.Write).Append('\0');
        return text.ToString();
    }

    /// <summary>A notification on the listen request's own answer stream, tagged with its id (<c>_meta</c>, <see cref="MetaKeys.SubscriptionId"/>) as SEP-2575 asks.</summary>
    private static Task SendAsync(RequestContext<SubscriptionsListenRequestParams> context, string method, JsonNode? parameters, CancellationToken cancellationToken)
    {
        var body = parameters as JsonObject ?? new JsonObject();
        var meta = body["_meta"] as JsonObject ?? new JsonObject();
        meta[MetaKeys.SubscriptionId] = JsonSerializer.SerializeToNode(context.JsonRpcRequest.Id, McpJsonUtilities.DefaultOptions);
        body["_meta"] = meta;
        // The request's own server routes it over the request's answer stream (each request of a stateless server has its own).
        return context.Server.SendMessageAsync(new JsonRpcNotification { Method = method, Params = body }, cancellationToken);
    }
}
