using System.ComponentModel;
using Application.Manager.Api.Accounts;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Application.Manager.Api.Mcp.Tools;

/// <summary>
/// The roles of accounts (docs/ROLES.md), read only: what each role may do and how many accounts hold it. Who holds a role is not told here, and
/// no tool gives or takes a role: that is done on the admin page or with the site admin key, never by an assistant.
/// </summary>
[McpServerToolType]
public sealed class RoleReadTools(IRoleStore roles)
{
    [McpServerTool(Name = "roles", ReadOnly = true, Idempotent = true, Destructive = false, OpenWorld = false)]
    [Description("The roles an account can have (user, admin, owner), what each may do, and how many accounts hold admin and owner. Counts only, no names. An owner is an "
                 + "admin who may also do the few things that otherwise need the site admin key (putting a custom event Live among them, docs/ROLES.md). There is no tool "
                 + "that gives or takes a role: that is done on the admin page or with the site admin key.")]
    public CallToolResult Roles()
    {
        var owners = roles.AccountsWith(Accounts.Roles.Owner).ToHashSet();
        var admins = roles.AccountsWith(Accounts.Roles.Admin).ToHashSet();
        admins.UnionWith(owners);
        return McpResults.Ok(new
        {
            roles = new object[]
            {
                new { name = Accounts.Roles.User, may = "Play, keep an account. Every account has it." },
                new { name = Accounts.Roles.Admin, accounts = admins.Count, may = "Use the admin page: rooms, gameplay, achievements, cosmetics, custom events as Off and Trial, the list of MCP keys." },
                new { name = Accounts.Roles.Owner, accounts = owners.Count, may = "Everything an admin may, and what otherwise needs the site admin key: put a custom event Live or change a Live one, make and revoke MCP keys, give and take the owner role." },
            },
            note = "An owner counts as an admin. Roles are given and taken on the admin page or with the site admin key (docs/ROLES.md); no MCP tool changes them, and an MCP key is never an owner.",
        });
    }
}
