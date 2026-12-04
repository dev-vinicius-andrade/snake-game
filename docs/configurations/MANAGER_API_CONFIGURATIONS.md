# Manager Api Configurations

The manager api configurations are stored inside the [here](../../src/Application/Application.Manager.Api/Configurations/appsettings.json).

All the configurations can be overrided using the .Net Core environment variables [pattern](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/?view=aspnetcore-8.0)


I'll not focus on the default .Net, Serilog configurations, if you want you can take a look in their official documentation.
- [Serilog](https://github.com/serilog/serilog-settings-configuration)
- [.Net Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/configuration/?view=aspnetcore-8.0)


# AppSettings

The appsettings is designed to configure some of the bootstrap configurations of the manager api.

```csharp
    public SwaggerConfiguration SwaggerConfiguration { get; set; } = null!;
    public CorsConfiguration CorsConfiguration { get; set; } = null!;
    public AuthConfiguration? Auth { get; set; }
    public RedisConfiguration RedisConfiguration { get; set; } = null!;
    public EventbusConfiguration EventbusConfiguration { get; set; } = null!;
```


## SwaggerConfiguration

The swagger configuration is used to configure the swagger documentation of the manager api.

```csharp
    public string Title { get; set; }
    public string Name { get; set; }
    public string Endpoint { get; set; } = "/swagger/v1/swagger.json";
    public string Version { get; set; } = "v1";
    public string Description { get; set; }
    public string Project { get; set; } = string.Empty;
    public List<string> Servers { get; set; } = new();
    public OpenApiSecurityScheme? AuthenticationConfiguration { get; set; }
```

| Property | Description | Default | Required |
| --- | --- | --- | --- |
| Title | The title of the swagger documentation | - | true |
| Name | The name of the swagger documentation | - | true |
| Endpoint | The endpoint of the swagger documentation | /swagger/v1/swagger.json | false |
| Version | The version of the swagger documentation | v1 | false |
| Description | The description of the swagger documentation | - | true |
| Project | The project of the swagger documentation | - | false |
| Servers | The servers of the swagger documentation | - | false |
| AuthenticationConfiguration | The authentication configuration of the swagger documentation | - | false |


You can find more information about the AuthenticationConfiguration [here](https://learn.microsoft.com/en-us/dotnet/api/microsoft.openapi.models.openapisecurityscheme)


## Cors Configurations

The Cors Configurations are used to configure the cross origin resource sharing configurations.

```csharp
    public bool AllowAll { get; set; } = true;
    public string PolicyName { get; set; } = CorsPolicyNames.DefaultCorsPolicy;
    public List<string> AllowedMethods { get; set; } = new();
    public List<string> AllowedOrigins { get; set; } = new();
    public List<string> AllowedOriginPatterns { get; set; } = new();
    public List<string> AllowedCredentials { get; set; } = new();
    public List<string> AllowedHeaders { get; set; } = new();
```

| Property | Description | Default Value | Required |
| --- | --- | --- | --- |
| AllowAll | Allow all origins, headers, methods, and credentials | true | false |
| PolicyName | The name of the policy when **AllowAll** is false | DefaultCorsPolicy | false |
| AllowedMethods | The allowed methods; empty means any | Empty List | false |
| AllowedOrigins | Exact origins let in when **AllowAll** is false, such as `https://snake.web.games.andradev.io` | Empty List | false |
| AllowedOriginPatterns | Origins let in when **AllowAll** is false, where the host may start with `*.` for any sub-domain: `https://*.itch.zone`. A pattern without a scheme is https. `*` alone or `*.zone` lets in nothing | Empty List | false |
| AllowedCredentials | Not used | Empty List | false |
| AllowedHeaders | The allowed headers; empty means any | Empty List | false |

If the AllowAll is set to true, the other lists are ignored: any origin is let in, with credentials (what the services have always done).
With AllowAll false, only the origins in AllowedOrigins and AllowedOriginPatterns get in, with credentials (SignalR and the account calls
send them), and nothing else. A site on the same host as the service (the home lab, where nginx serves `/api` and `/game`) needs no entry.

Environment override, as for any list: `AppSettings__CorsConfiguration__AllowAll=false`,
`AppSettings__CorsConfiguration__AllowedOriginPatterns__0=https://*.itch.zone`, `..._1=https://*.hwcdn.net`. See `docs/ITCH.md`.

## Redis Configuration

The redis configuration is used to help SignalR to use redis to persist the connections.
In the future, I plan to use redis to persist the server state, like total rooms, total players, etc.


```csharp
	public string Host { get; set; } = null!;
    public int? Port { get; set; }
    public string? ChannelPrefix { get; set; }
    public string? Password { get; set; }
```


| Property | Description | Default Value | Required |
| --- | --- | --- | --- |
| Host | The host of the redis server | - | true |
| Port | The port of the redis server | 6379 | false |
| ChannelPrefix | The channel prefix of the redis server | - | false |
| Password | The password of the redis server | - | false |

## Eventbus Configuration

The EventBus Configurations are used to configure the connection string(uri) of the event bus.

```csharp
	public string ConnectionString { get; set; } = null!;
```

| Property | Description | Default Value | Required |
| --- | --- | --- | --- |
| ConnectionString | The connection string of the event bus | null | true |

As we are using RabbitMQ as the event bus, you can take a look at the [RabbitMQ Connection String](https://www.rabbitmq.com/uri-spec.html) documentation.

## Auth Configuration
The auth configuration is used to define the valid api keys that the game server can use to authenticate with the manager api.

```csharp
    public List<string>? ApiKeys { get; set; }
```
As I said before, I didn't focus on adding a reliable authentication mechanism, so I'm using a simple api key to authenticate the game server with the management api and avoid unauthorized access.


| Property | Description | Default Value | Required |
| --- | --- | --- | --- |
| ApiKeys | The list of valid api keys | - | false |
| McpReadKeys | Keys of the MCP server (`/mcp`, [MCP.md](../MCP.md)) that may only read (env `AuthConfiguration__McpReadKeys__0`). At least 32 characters; never a site admin key | Empty List | false |
| McpAdminKeys | Keys of the MCP server that may also change the gameplay config, two calls per change (env `AuthConfiguration__McpAdminKeys__0`). Same rules | Empty List | false |

If the ApiKeys is not set, the manager api will not require any api key to authenticate the game server.

With no McpReadKeys and no McpAdminKeys, the MCP server is off and `/mcp` answers 404.

## Moved to the game settings

These sections are gone from the appsettings; their numbers are game settings, stored with the gameplay config, changed on the Rules tab or by MCP
and read at each request ([GAME_SETTINGS.md](../GAME_SETTINGS.md)). The defaults are the values the sections had, so a deploy that set none of
them plays the same. An environment variable that still sets one (`BotCareer__...`, `CosmeticDrops__...`, `KeptLives__...`) is ignored.

| Old section | Now |
| --- | --- |
| `BotCareer` | `botCareer.*` (owner only) |
| `CosmeticDrops` | `cosmeticDrops.*` |
| `KeptLives` | `keptLives.keepMinutes`, `keptLives.pausedHours` |

## Accounts Configuration
Where the player accounts are kept (see [ACCOUNTS.md](../ACCOUNTS.md)). Like `AuthConfiguration`, this section is at the root of the
appsettings, not inside `AppSettings`.

| Property | Description | Default Value | Required |
| --- | --- | --- | --- |
| StorePath | The JSON file the accounts are kept in (env `AccountsConfiguration__StorePath`). Empty: memory only, the accounts are gone at restart | "" | false |
| StatsPath | The JSON file the players' stats and unlocked achievements are kept in (env `AccountsConfiguration__StatsPath`, see [ACHIEVEMENTS.md](../ACHIEVEMENTS.md)). Empty: memory only, the stats are gone at restart | "" | false |

## Game Styles Configuration
Where the game styles are read from (see [GAME_STYLES.md](../GAME_STYLES.md)): a folder of a GitHub repository, read live through the contents API and
`raw.githubusercontent.com`. At the root of the appsettings, not inside `AppSettings` (env `GameStylesConfiguration__Branch` and so on).

| Property | Description | Default Value | Required |
| --- | --- | --- | --- |
| Owner | The owner of the repository | dev-vinicius-andrade | false |
| Repo | The repository | snake-game | false |
| Branch | The branch the styles are read from | main | false |
| Path | The folder of the styles | game-styles | false |
| CacheSeconds | How long the list of styles is kept before GitHub is asked again (0 to 86400) | 300 | false |
| TimeoutSeconds | How long one read of the folder may take before it is given up and the last list kept as stale (1 to 120) | 10 | false |
| Token | A GitHub token, sent only to GitHub. Not needed for the public repository | null | false |



