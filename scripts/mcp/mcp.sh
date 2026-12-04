#!/usr/bin/env bash
# Talk to the snake game's MCP server (docs/MCP.md) from a shell, for agents and people.
#
#   scripts/mcp/mcp.sh check                    # can we reach the server with the key?
#   scripts/mcp/mcp.sh tools                    # list the tools this key may call
#   scripts/mcp/mcp.sh describe <tool>          # a tool's description and input schema
#   scripts/mcp/mcp.sh call <tool> ['<json>']   # call a tool with JSON arguments
#   scripts/mcp/mcp.sh register [name]          # add the server to Claude Code (claude mcp add)
#
# Settings, first found wins:
#   SNAKE_MCP_URL     server address   (default https://snake.web.games.andradev.io/api/mcp)
#   SNAKE_MCP_KEY     the MCP key      (environment, then the .env file, then gopass)
#   SNAKE_MCP_GOPASS  gopass path of the key, used when no key is set
#   SNAKE_MCP_ENV     .env file to read (default scripts/mcp/.env, next to this script)
#
# The key is never printed. Write tools take two calls: the first answers with a summary and a
# confirm token; only make the second call when a person has said yes to that summary.
set -euo pipefail

export PYTHONIOENCODING=utf-8  # tool texts hold Portuguese; a Windows console code page must not break the print
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
env_file="${SNAKE_MCP_ENV:-$here/.env}"

die() { echo "mcp: $*" >&2; exit 1; }

read_env_file() {
  [ -f "$env_file" ] || return 0
  local line name value
  while IFS= read -r line || [ -n "$line" ]; do
    line="${line%$'\r'}"
    case "$line" in ''|'#'*) continue ;; esac
    name="${line%%=*}"; value="${line#*=}"
    name="${name// /}"
    value="${value%\"}"; value="${value#\"}"; value="${value%\'}"; value="${value#\'}"
    case "$name" in
      SNAKE_MCP_URL|SNAKE_MCP_KEY|SNAKE_MCP_GOPASS)
        [ -n "${!name:-}" ] || export "$name=$value" ;;
    esac
  done < "$env_file"
}

load_settings() {
  read_env_file
  url="${SNAKE_MCP_URL:-https://snake.web.games.andradev.io/api/mcp}"
  key="${SNAKE_MCP_KEY:-}"
  if [ -z "$key" ] && [ -n "${SNAKE_MCP_GOPASS:-}" ]; then
    command -v gopass >/dev/null 2>&1 || die "SNAKE_MCP_GOPASS is set but gopass is not installed"
    key="$(gopass show -o "$SNAKE_MCP_GOPASS" 2>/dev/null)" || die "gopass could not read $SNAKE_MCP_GOPASS"
  fi
  [ -n "$key" ] || die "no key: set SNAKE_MCP_KEY, put it in $env_file, or set SNAKE_MCP_GOPASS"
}

# Pretty-print JSON from stdin with whatever is installed.
pretty() {
  if command -v jq >/dev/null 2>&1; then jq .
  elif command -v python3 >/dev/null 2>&1; then python3 -m json.tool
  else cat; fi
}

# POST one JSON-RPC request; print the JSON result (or die with the error). The server may answer
# plain JSON or a server-sent event stream; both are handled.
rpc() {
  local method="$1" params="${2:-{\}}" body status raw
  body="{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"$method\",\"params\":$params}"
  raw="$(mktemp)"
  status="$(curl -sS -o "$raw" -w '%{http_code}' -X POST "$url" \
    -H "Authorization: Bearer $key" \
    -H 'Content-Type: application/json' \
    -H 'Accept: application/json, text/event-stream' \
    -H 'MCP-Protocol-Version: 2025-06-18' \
    --data-binary "$body")" || { rm -f "$raw"; die "could not reach $url"; }
  case "$status" in
    200) ;;
    401|403) rm -f "$raw"; die "HTTP $status: the key was refused (wrong, revoked or expired)" ;;
    404) rm -f "$raw"; die "HTTP 404: wrong address, or MCP is off (no key works yet, docs/MCP.md)" ;;
    *) echo "mcp: HTTP $status from $url" >&2; head -c 500 "$raw" >&2; echo >&2; rm -f "$raw"; exit 1 ;;
  esac
  if grep -q '^data:' "$raw"; then
    grep '^data:' "$raw" | sed 's/^data: \{0,1\}//' | tail -n 1
  else
    cat "$raw"
  fi
  rm -f "$raw"
}

needs_python() { command -v python3 >/dev/null 2>&1 || die "this command needs python3 (or use: call ... and read the raw JSON)"; }

cmd_check() {
  rpc initialize '{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"snake-mcp-script","version":"1"}}' >/dev/null
  echo "ok: $url answers and the key is accepted"
}

cmd_tools() {
  local reply; reply="$(rpc tools/list)"
  if command -v python3 >/dev/null 2>&1; then
    printf '%s' "$reply" | python3 -c '
import json, sys
reply = json.load(sys.stdin)
if "error" in reply: sys.exit("mcp: " + json.dumps(reply["error"]))
tools = reply["result"]["tools"]
for t in sorted(tools, key=lambda t: t["name"]):
    kind = "read " if (t.get("annotations") or {}).get("readOnlyHint") else "WRITE"
    first = (t.get("description") or "").strip().split(". ")[0][:110]
    name = t["name"]
    print(f"{kind}  {name:<32} {first}")
print(f"\n{len(tools)} tools. Details: mcp.sh describe <tool>")
'
  else
    printf '%s' "$reply" | pretty
  fi
}

cmd_describe() {
  [ -n "${1:-}" ] || die "usage: mcp.sh describe <tool>"
  needs_python
  rpc tools/list | python3 -c '
import json, sys
name = sys.argv[1]
tools = json.load(sys.stdin)["result"]["tools"]
match = [t for t in tools if t["name"] == name]
if not match: sys.exit(f"mcp: no tool named {name} for this key")
print(json.dumps(match[0], indent=2, ensure_ascii=False))
' "$1"
}

cmd_call() {
  [ -n "${1:-}" ] || die "usage: mcp.sh call <tool> ['<json arguments>']"
  local tool="$1" args="${2:-{\}}" reply
  reply="$(rpc tools/call "{\"name\":\"$tool\",\"arguments\":$args}")"
  if ! command -v python3 >/dev/null 2>&1; then printf '%s\n' "$reply" | pretty; return; fi
  # Print what the tool said (its text, as pretty JSON when it is JSON); exit 1 when the tool reports an error.
  printf '%s' "$reply" | python3 -c '
import json, sys
reply = json.load(sys.stdin)
if "error" in reply: sys.exit("mcp: " + json.dumps(reply["error"], ensure_ascii=False))
result = reply.get("result", {})
for part in result.get("content", []):
    text = part.get("text")
    if text is None: print(json.dumps(part, indent=2, ensure_ascii=False)); continue
    try: print(json.dumps(json.loads(text), indent=2, ensure_ascii=False))
    except ValueError: print(text)
if result.get("isError"): sys.exit(1)
'
}

cmd_register() {
  local name="${1:-snake}"
  command -v claude >/dev/null 2>&1 || die "claude CLI not found"
  # The key goes to Claude Code's own config (local scope), not to this repo.
  claude mcp add --scope local --transport http "$name" "$url" --header "Authorization: Bearer $key" >/dev/null
  echo "added MCP server '$name' ($url) to Claude Code, local scope. Restart the session to load its tools."
}

command="${1:-}"; shift || true
case "$command" in
  check)    load_settings; cmd_check ;;
  tools)    load_settings; cmd_tools ;;
  describe) load_settings; cmd_describe "$@" ;;
  call)     load_settings; cmd_call "$@" ;;
  register) load_settings; cmd_register "$@" ;;
  *) sed -n '2,19p' "$0" | sed 's/^# \{0,1\}//'; exit 1 ;;
esac
