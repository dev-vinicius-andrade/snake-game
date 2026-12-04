<#
Talk to the snake game's MCP server (docs/MCP.md) from PowerShell, for agents and people.
Works on Windows PowerShell 5.1 and PowerShell 7.

  scripts/mcp/mcp.ps1 check                    # can we reach the server with the key?
  scripts/mcp/mcp.ps1 tools                    # list the tools this key may call
  scripts/mcp/mcp.ps1 describe <tool>          # a tool's description and input schema
  scripts/mcp/mcp.ps1 call <tool> ['<json>']   # call a tool with JSON arguments
  scripts/mcp/mcp.ps1 register [name]          # add the server to Claude Code (claude mcp add)

Settings, first found wins:
  SNAKE_MCP_URL     server address   (default https://snake.web.games.andradev.io/api/mcp)
  SNAKE_MCP_KEY     the MCP key      (environment, then the .env file, then gopass)
  SNAKE_MCP_GOPASS  gopass path of the key, used when no key is set
  SNAKE_MCP_ENV     .env file to read (default scripts/mcp/.env, next to this script)

The key is never printed. Write tools take two calls: the first answers with a summary and a
confirm token; only make the second call when a person has said yes to that summary.
#>
param(
    [Parameter(Position = 0)][string]$Command,
    [Parameter(Position = 1)][string]$Name,
    [Parameter(Position = 2)][string]$Arguments = '{}'
)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

function Stop-Mcp([string]$Message) { [Console]::Error.WriteLine("mcp: $Message"); exit 1 }

function Read-EnvFile([string]$Path) {
    $values = @{}
    if (-not (Test-Path $Path)) { return $values }
    foreach ($line in Get-Content $Path) {
        $trimmed = $line.Trim()
        if ($trimmed -eq '' -or $trimmed.StartsWith('#') -or -not $trimmed.Contains('=')) { continue }
        $parts = $trimmed.Split('=', 2)
        $values[$parts[0].Trim()] = $parts[1].Trim().Trim('"').Trim("'")
    }
    return $values
}

function Get-Setting([string]$Key, [hashtable]$FromFile) {
    $fromEnvironment = [Environment]::GetEnvironmentVariable($Key)
    if ($fromEnvironment) { return $fromEnvironment }
    return $FromFile[$Key]
}

function Get-McpSettings {
    $envFile = [Environment]::GetEnvironmentVariable('SNAKE_MCP_ENV')
    if (-not $envFile) { $envFile = Join-Path $PSScriptRoot '.env' }
    $fromFile = Read-EnvFile $envFile
    $url = Get-Setting 'SNAKE_MCP_URL' $fromFile
    if (-not $url) { $url = 'https://snake.web.games.andradev.io/api/mcp' }
    $key = Get-Setting 'SNAKE_MCP_KEY' $fromFile
    $gopassPath = Get-Setting 'SNAKE_MCP_GOPASS' $fromFile
    if (-not $key -and $gopassPath) {
        if (-not (Get-Command gopass -ErrorAction SilentlyContinue)) { Stop-Mcp 'SNAKE_MCP_GOPASS is set but gopass is not installed' }
        $key = (& gopass show -o $gopassPath 2>$null | Out-String).Trim()
        if (-not $key) { Stop-Mcp "gopass could not read $gopassPath" }
    }
    if (-not $key) { Stop-Mcp "no key: set SNAKE_MCP_KEY, put it in $envFile, or set SNAKE_MCP_GOPASS" }
    return @{ Url = $url; Key = $key }
}

# POST one JSON-RPC request and return the parsed reply. The server may answer plain JSON or a
# server-sent event stream; both are handled.
function Invoke-Rpc([hashtable]$Settings, [string]$Method, [string]$ParamsJson = '{}') {
    $body = '{"jsonrpc":"2.0","id":1,"method":"' + $Method + '","params":' + $ParamsJson + '}'
    $headers = @{
        Authorization          = "Bearer $($Settings.Key)"
        Accept                 = 'application/json, text/event-stream'
        'MCP-Protocol-Version' = '2025-06-18'
    }
    try {
        $response = Invoke-WebRequest -Uri $Settings.Url -Method Post -Headers $headers -ContentType 'application/json' `
            -Body ([Text.Encoding]::UTF8.GetBytes($body)) -UseBasicParsing
    }
    catch {
        $status = $null
        if ($_.Exception.Response) { $status = [int]$_.Exception.Response.StatusCode }
        if ($status -eq 401 -or $status -eq 403) { Stop-Mcp "HTTP ${status}: the key was refused (wrong, revoked or expired)" }
        if ($status -eq 404) { Stop-Mcp 'HTTP 404: wrong address, or MCP is off (no key works yet, docs/MCP.md)' }
        if ($status) { Stop-Mcp "HTTP $status from $($Settings.Url)" }
        Stop-Mcp "could not reach $($Settings.Url): $($_.Exception.Message)"
    }
    # JSON is UTF-8; Windows PowerShell guesses another code page when the reply names no charset.
    $content = [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray())
    $dataLines = @($content -split "`n" | Where-Object { $_ -match '^data:' } | ForEach-Object { ($_ -replace '^data: ?', '').TrimEnd("`r") })
    if ($dataLines.Count -gt 0) { $content = $dataLines[-1] }
    $reply = $content | ConvertFrom-Json
    if ($reply.error) { Stop-Mcp ($reply.error | ConvertTo-Json -Depth 20 -Compress) }
    return $reply
}

function Invoke-Check([hashtable]$Settings) {
    Invoke-Rpc $Settings 'initialize' '{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"snake-mcp-script","version":"1"}}' | Out-Null
    Write-Output "ok: $($Settings.Url) answers and the key is accepted"
}

function Show-Tools([hashtable]$Settings) {
    $tools = (Invoke-Rpc $Settings 'tools/list').result.tools | Sort-Object name
    foreach ($tool in $tools) {
        $kind = 'WRITE'
        if ($tool.annotations -and $tool.annotations.readOnlyHint) { $kind = 'read ' }
        $first = ("$($tool.description)".Trim() -split '\. ')[0]
        if ($first.Length -gt 110) { $first = $first.Substring(0, 110) }
        Write-Output ('{0}  {1,-32} {2}' -f $kind, $tool.name, $first)
    }
    Write-Output ''
    Write-Output "$(@($tools).Count) tools. Details: mcp.ps1 describe <tool>"
}

function Show-Tool([hashtable]$Settings, [string]$ToolName) {
    if (-not $ToolName) { Stop-Mcp 'usage: mcp.ps1 describe <tool>' }
    $tool = (Invoke-Rpc $Settings 'tools/list').result.tools | Where-Object { $_.name -eq $ToolName }
    if (-not $tool) { Stop-Mcp "no tool named $ToolName for this key" }
    $tool | ConvertTo-Json -Depth 30
}

function Invoke-Tool([hashtable]$Settings, [string]$ToolName, [string]$ArgumentsJson) {
    if (-not $ToolName) { Stop-Mcp "usage: mcp.ps1 call <tool> ['<json arguments>']" }
    $params = '{"name":"' + $ToolName + '","arguments":' + $ArgumentsJson + '}'
    $result = (Invoke-Rpc $Settings 'tools/call' $params).result
    # Print what the tool said (its text, as pretty JSON when it is JSON); exit 1 when the tool reports an error.
    foreach ($part in @($result.content)) {
        if ($null -eq $part.text) { $part | ConvertTo-Json -Depth 30; continue }
        try { $part.text | ConvertFrom-Json | ConvertTo-Json -Depth 30 }
        catch { Write-Output $part.text }
    }
    if ($result.isError) { exit 1 }
}

function Register-Server([hashtable]$Settings, [string]$ServerName) {
    if (-not $ServerName) { $ServerName = 'snake' }
    if (-not (Get-Command claude -ErrorAction SilentlyContinue)) { Stop-Mcp 'claude CLI not found' }
    # The key goes to Claude Code's own config (local scope), not to this repo.
    & claude mcp add --scope local --transport http $ServerName $Settings.Url --header "Authorization: Bearer $($Settings.Key)" | Out-Null
    Write-Output "added MCP server '$ServerName' ($($Settings.Url)) to Claude Code, local scope. Restart the session to load its tools."
}

switch ($Command) {
    'check'    { Invoke-Check (Get-McpSettings) }
    'tools'    { Show-Tools (Get-McpSettings) }
    'describe' { Show-Tool (Get-McpSettings) $Name }
    'call'     { Invoke-Tool (Get-McpSettings) $Name $Arguments }
    'register' { Register-Server (Get-McpSettings) $Name }
    default    { Get-Content $PSCommandPath -TotalCount 18 | Select-Object -Skip 1 | Write-Output; exit 1 }
}
