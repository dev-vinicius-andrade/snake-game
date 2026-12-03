using System.Text.Json;
using System.Text.Json.Nodes;
using Application.Manager.Api.Mcp;
using Application.Manager.Api.Mcp.Generated;
using Application.Manager.Api.Tests.Persistence;
using Domain.Game.Rules;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Application.Manager.Api.Tests.Mcp;

/// <summary>
/// How a client of the stateless MCP server learns its tool list changed (docs/MCP.md, "The list changes with the config"): a <c>subscriptions/listen</c>
/// request (MCP 2026-07-28) whose answer stream carries <c>notifications/tools/list_changed</c> each time the tools that key may see change, and nothing else.
/// </summary>
public sealed class McpToolListChangedTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    /// <summary>Long enough for a notification that should not come to have come.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(400);

    /// <summary>A source of generated tools a test changes by hand.</summary>
    private sealed class HandSource : IMcpGeneratedToolSource
    {
        private readonly List<McpGeneratedTool> _tools = [];

        public event EventHandler? Changed;

        public IReadOnlyList<McpGeneratedTool> Tools(bool isOwner)
        {
            lock (_tools) return _tools.Where(tool => isOwner || !tool.OwnerOnly).ToList();
        }

        public ValueTask<CallToolResult> CallAsync(McpGeneratedCall call, CancellationToken cancellationToken) => ValueTask.FromResult(McpResults.Ok(new { call.Name }));

        public void Add(string name, bool write = false, bool ownerOnly = false)
        {
            lock (_tools) _tools.Add(new McpGeneratedTool(name, "A tool made by the test.", JsonSerializer.SerializeToElement(new { type = "object" }), write, ownerOnly));
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>A client listening for its tool list: the acknowledgement, every list_changed it is told, and the listen request itself.</summary>
    private sealed class Listening : IAsyncDisposable
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly List<IAsyncDisposable> _handlers = [];
        private int _told;

        private Listening(McpClient client) => Client = client;

        public McpClient Client { get; }
        public TaskCompletionSource<JsonNode?> Acknowledged { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ToldOnce { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public List<JsonNode?> ToldParams { get; } = [];
        public int Told => Volatile.Read(ref _told);
        public Task<JsonRpcResponse> Request { get; private set; } = Task.FromResult<JsonRpcResponse>(null!);

        public static async Task<Listening> StartAsync(McpTestHost host, string key, bool tools = true)
        {
            var listening = new Listening(await host.ClientAsync(key));
            listening._handlers.Add(listening.Client.RegisterNotificationHandler(NotificationMethods.SubscriptionsAcknowledgedNotification, (notification, _) =>
            {
                listening.Acknowledged.TrySetResult(notification.Params);
                return ValueTask.CompletedTask;
            }));
            listening._handlers.Add(listening.Client.RegisterNotificationHandler(NotificationMethods.ToolListChangedNotification, (notification, _) =>
            {
                lock (listening.ToldParams) listening.ToldParams.Add(notification.Params);
                Interlocked.Increment(ref listening._told);
                listening.ToldOnce.TrySetResult();
                return ValueTask.CompletedTask;
            }));
            var notifications = tools ? new JsonObject { ["toolsListChanged"] = true } : new JsonObject { ["promptsListChanged"] = true };
            listening.Request = listening.Client.SendRequestAsync(new JsonRpcRequest
            {
                Method = RequestMethods.SubscriptionsListen,
                Params = new JsonObject { ["notifications"] = notifications },
            }, listening._stop.Token);
            await listening.Acknowledged.Task.WaitAsync(Wait);
            return listening;
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            try
            {
                await Request.WaitAsync(Wait);
            }
            catch (Exception exception) when (exception is OperationCanceledException or McpException)
            {
            }
            foreach (var handler in _handlers) await handler.DisposeAsync();
            await Client.DisposeAsync();
            _stop.Dispose();
        }
    }

    private static Task<McpTestHost> HostAsync(HandSource source, PersistenceTestHost? database = null)
        => McpTestHost.StartAsync(database: database?.Factory, configure: services => services.AddSingleton<IMcpGeneratedToolSource>(source));

    [Fact]
    public async Task TheServer_StaysStateless_AndOffersListChanged_ToAClientOfTheNewRevision()
    {
        await using var host = await HostAsync(new HandSource());
        await using var client = await host.ClientAsync(McpTestHost.AdminKey);

        Assert.Equal("2026-07-28", client.NegotiatedProtocolVersion);
        Assert.Null(client.SessionId);
        Assert.True(client.ServerCapabilities.Tools?.ListChanged);
    }

    [Fact]
    public async Task AClientOfTheInitializeHandshake_StillWorksWithoutASession_AndIsPromisedNoListChanged()
    {
        await using var host = await HostAsync(new HandSource());
        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(host.Http.BaseAddress!, McpServiceCollectionExtensions.Path),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + McpTestHost.ReadKey },
        }, host.Http, Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance, ownsHttpClient: false);
        await using var client = await McpClient.CreateAsync(transport, new McpClientOptions { ProtocolVersion = "2025-11-25" });

        Assert.Equal("2025-11-25", client.NegotiatedProtocolVersion);
        Assert.Null(client.SessionId);
        Assert.NotEqual(true, client.ServerCapabilities.Tools?.ListChanged);
        Assert.Contains("game_settings", (await client.ListToolsAsync()).Select(tool => tool.Name));
    }

    [Fact]
    public async Task AListeningClient_IsTold_WhenItsToolsChange_AndNotWhenOnlyTheRevisionMoves()
    {
        var source = new HandSource();
        await using var host = await HostAsync(source);
        var watcher = host.Services.GetRequiredService<McpConfigRevisionWatcher>();
        watcher.Check();
        await using var listening = await Listening.StartAsync(host, McpTestHost.AdminKey);

        var acknowledged = (await listening.Acknowledged.Task)!;
        Assert.True(acknowledged["notifications"]?["toolsListChanged"]?.GetValue<bool>());
        Assert.Null(acknowledged["notifications"]?["promptsListChanged"]);
        host.Store.Update(host.Store.Current.Config with { SnakeRules = new SnakeRulesOptions { ShotCostMass = 4 } });
        Assert.True(watcher.Check());
        await Task.Delay(Quiet);
        Assert.Equal(0, listening.Told);

        source.Add("hand_made_tool");

        await listening.ToldOnce.Task.WaitAsync(Wait);
        Assert.Equal(1, listening.Told);
        Assert.Contains("hand_made_tool", (await listening.Client.ListToolsAsync()).Select(tool => tool.Name));
        // tagged with the listen request's id, as SEP-2575 asks
        lock (listening.ToldParams) Assert.NotNull(listening.ToldParams.Single()?["_meta"]?[MetaKeys.SubscriptionId]);
    }

    [Fact]
    public async Task AKeyIsToldOnlyOfTheToolsItMaySee_NeverOfAnOwnerOnlyOrAWriteToolItCannotSee()
    {
        var source = new HandSource();
        await using var host = await HostAsync(source);
        await using var admin = await Listening.StartAsync(host, McpTestHost.AdminKey);
        await using var reader = await Listening.StartAsync(host, McpTestHost.ReadKey);

        source.Add("owners_only_tool", write: true, ownerOnly: true);
        await Task.Delay(Quiet);
        Assert.Equal((0, 0), (admin.Told, reader.Told));

        source.Add("a_write_tool", write: true);
        await admin.ToldOnce.Task.WaitAsync(Wait);
        await Task.Delay(Quiet);
        Assert.Equal((1, 0), (admin.Told, reader.Told));

        source.Add("a_read_tool");
        await reader.ToldOnce.Task.WaitAsync(Wait);
        Assert.Equal(1, reader.Told);
    }

    [Fact]
    public async Task TheOwnersKey_IsToldOfAnOwnerOnlyTool()
    {
        var source = new HandSource();
        using var database = new PersistenceTestHost();
        await using var host = await HostAsync(source, database);
        var made = host.Services.GetRequiredService<McpKeyAdmin>().Create("Owner laptop", "admin", "never", byOwner: true);
        await using var owner = await Listening.StartAsync(host, made.Key!);

        source.Add("owners_only_tool", write: true, ownerOnly: true);

        await owner.ToldOnce.Task.WaitAsync(Wait);
        Assert.Equal(1, owner.Told);
    }

    [Fact]
    public async Task AKeyRevokedWhileListening_EndsTheStream_AndIsToldNothing()
    {
        var source = new HandSource();
        using var database = new PersistenceTestHost();
        await using var host = await HostAsync(source, database);
        var admin = host.Services.GetRequiredService<McpKeyAdmin>();
        var made = admin.Create("Laptop", "admin", "never", byOwner: true);
        await using var listening = await Listening.StartAsync(host, made.Key!);

        Assert.Equal(McpKeyOutcome.Done, admin.Revoke(Guid.Parse(made.Listing!.Id!)).Outcome);
        source.Add("hand_made_tool");

        var ended = await listening.Request.WaitAsync(Wait);
        Assert.NotNull(ended.Result);
        Assert.Equal(0, listening.Told);
    }

    [Fact]
    public async Task AListenForNothingItOffers_IsAcknowledgedEmpty_AndEnds()
    {
        await using var host = await HostAsync(new HandSource());
        await using var listening = await Listening.StartAsync(host, McpTestHost.ReadKey, tools: false);

        await listening.Request.WaitAsync(Wait);
        var acknowledged = (await listening.Acknowledged.Task)!;
        Assert.Empty(acknowledged["notifications"]!.AsObject());
    }

    [Fact]
    public async Task APlainPostClient_StillWorks_WithoutASessionOrAListen()
    {
        await using var host = await HostAsync(new HandSource());
        var request = new HttpRequestMessage(HttpMethod.Post, McpServiceCollectionExtensions.Path)
        {
            Content = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}""", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", McpTestHost.ReadKey);

        var response = await host.Http.SendAsync(request);

        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Mcp-Session-Id"));
        Assert.Contains("game_settings", await response.Content.ReadAsStringAsync());
    }
}
