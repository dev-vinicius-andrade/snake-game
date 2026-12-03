# Roles (who can manage the game)

An account has roles. Three exist:

| Role | Can |
|---|---|
| `user` | play. Every account has it, it is never stored. |
| `admin` | everything a user can, and use the **admin page**: the gameplay config (perks, prizes, world events, the boss), the rooms, and who else is an admin. |
| `owner` | everything an admin can, and what otherwise needs the site admin key: put a custom event Live or change a Live one, make and revoke MCP keys, and say who else is an owner. An owner counts as an admin without holding that role too. |

The role belongs to the **account**, so it follows the player to any device they sign in on. It is looked at on **every admin request**, so taking
it away works at once, even in a browser that is still signed in.

## Getting in

The admin api (`/admin/...`) lets a request through when it comes from:

1. a player who is signed in (`Authorization: Bearer <device token>`, which the site already sends) **and has the `admin` or the `owner` role**, or
2. a request with one of the configured **admin keys** in `X-Admin-Key` (`AuthConfiguration:AdminApiKeys`). The key is how you get in before anyone has
   the role, and for scripts. A key that is sent and is wrong is refused whatever else comes with the request.

Signed in without the role is `403`; no key and not signed in, or an unknown token, is `401`.

## Making the first admin

The role needs the database (docs/DATABASE.md); without one, roles are kept in memory and are gone at restart, so use the key.

With the admin key, naming the player as they sign in, `Name#09291` (name, then tag):

```bash
curl -X PUT -H "X-Admin-Key: $ADMIN_KEY" https://snake.web.games.andradev.io/api/admin/roles/admin/Vini/9291
```

Or in the database, as a user that can write:

```sql
INSERT INTO account_roles (account_id, role)
SELECT id, 'admin' FROM accounts WHERE username_key = 'vini' AND tag = 9291;
```

After that the player opens the admin page signed in, with no key.

## The api

| | |
|---|---|
| `GET /accounts/me` | answers with `roles`: `["user"]`, or `["user", "admin"]` |
| `GET /admin/roles` | the roles there are, and the admins (by the name other players see, and by `Name#tag`) |
| `PUT /admin/roles/{role}/{username}/{tag}` | gives the role. `204`; `404 unknownAccount`; `400 unknownRole` |
| `DELETE /admin/roles/{role}/{username}/{tag}` | takes it away. `204`; `404 roleNotHeld` or `unknownAccount`; `409 cannotRevokeSelf` |

Nobody takes the admin or the owner role from themself, so the game is not left without one by accident (the admin key can still).
`GET /admin/roles` also lists the `owners` and says whether the request is the owner's (`isOwner`).

## What only the owner can do

The **owner** is a request with the site admin key, or a signed-in account with the `owner` role; a signed-in admin is not. Only the owner
may put a custom event Live or change a Live one ([CUSTOM_EVENTS.md](CUSTOM_EVENTS.md)), make or revoke MCP keys
([MCP.md](MCP.md#keys-made-on-the-admin-page)), and give or take the `owner` role. A signed-in admin sees those keys' list (nothing secret)
and gets `403 ownerOnly` on any of these.

### Making the first owner

The site admin key is the only way to the first owner. On the admin page, signed in with the account that is to be the owner:

1. press **Use the admin key** (in the Keys box of the MCP tab, in the notice of the Events tab, or at the foot of the page) and enter it;
2. press **Make Name#tag the owner** at the foot of the page.

The page then goes on as the account and forgets the key; from then on that account needs no key on any device. The same by hand:
`PUT /admin/roles/owner/{username}/{tag}` with `X-Admin-Key`. An owner gives the role to another account the same way, with no key.

The MCP read tool `roles` tells what each role may do and how many accounts hold admin and owner, with no names. No MCP tool gives or
takes a role, and an MCP key holds no role. An admin MCP key that the owner made on the admin page does act as the owner for the owner-only game
settings (the Bots category), and for nothing else of this list ([MCP.md](MCP.md#keys-of-the-owner)); any other MCP key never does.

## Tables

`roles` (`user`, `admin`, and `owner` since the migration `OwnerRole`) and `account_roles` (account, role; both linked, so an account that is deleted loses its roles).
