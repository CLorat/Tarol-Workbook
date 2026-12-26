# Workbook in Claude and Microsoft Copilot (MCP)

Workbook has an MCP server at `/mcp` (Streamable HTTP, stateless; W-41). A signed-in person's AI assistant can read checklists
and runs, and write new checklists as drafts. It is **off** until `Workbook:Mcp:Enabled` is `true`.

| Tool | Does | Role |
|---|---|---|
| `list_checklists`, `get_checklist` | the checklists; one with its text | admin, worker |
| `list_runs`, `get_run` | the filled-in checklists with their number of deviations; one with its questions, answers and notes | admin, worker |
| `checklist_language` | how checklists are written | admin |
| `create_checklist` | a new checklist as a **draft**, answered with its link; a text with mistakes creates nothing and answers them by line | admin |

Nothing releases a checklist (for testing or for work), changes or retires a checklist, or touches a run. Each tool runs the entries of `/api` as the caller, so
roles, checks and the history are the app's. A checklist's history says when a change came through an assistant (below). Answers hold what the runs hold, workers' names included: they go to the assistant
the person uses. Photos and the audit trail are left out.

## Settings

| Setting | Value |
|---|---|
| `Workbook:Mcp:Enabled` | `true` |
| `Workbook:Mcp:Url` | the public address, `https://<host>/mcp`: no slash at the end |
| `Workbook:Mcp:Clients:<name>` | optional: an assistant's client id, for its name in the history, e.g. `Workbook:Mcp:Clients:Claude` |
| `Workbook:EntraId:TenantId`, `Workbook:EntraId:ClientId` | the directory and the app registration ([sign-in.md](sign-in.md)) |

Outside Development the host doesn't start with MCP on and without Entra ID, nor without the address. The test site's shared
password at the proxy would stop an assistant: `/mcp` and `/.well-known/oauth-protected-resource/mcp` have to pass it.

The app registration is the one people sign in to the app with: [sign-in.md](sign-in.md). For MCP it needs three things more:

1. *Expose an API*: the address, `https://<host>/mcp`, as an Application ID URI, letter by letter and without a slash at the
   end. Claude names it as the OAuth resource, and Entra ID answers `AADSTS9010010` when it isn't registered. The domain has to
   be verified in the directory. When it replaces `api://<client id>`, set `Workbook:EntraId:ApiScope` to
   `https://<host>/mcp/access_as_user`, as the app asks for that scope too.
2. *Authentication*, platform **Web**: the redirect addresses of the assistants, below.
3. *Certificates & secrets*: a client secret for the assistants. It goes into their settings, never into Workbook's.

## "Via Claude" in the history

A checklist's page shows admins who changed it and when, and "via an AI assistant" when the change came through `/mcp` (W-47). The
host records that itself; nothing needs to be set. For the assistant's name, set `Workbook:Mcp:Clients:Claude` to the client id
Claude signs in with. While only one assistant uses the app's own registration, that id is right. **Two assistants need two
client ids** (the host doesn't start with one id under two names), so each gets a registration of its own **[unverified]**:

1. *App registrations → New registration*, single tenant, e.g. "Workbook – Claude", with the assistant's redirect address under
   *Web* and a client secret of its own.
2. Its *API permissions → My APIs → Workbook*: the delegated permission `access_as_user`, with admin consent.
3. The assistant's settings get this registration's client id and secret; the address and the scope stay. Roles are still
   assigned on Workbook's own registration.

Changes from before W-47 say nothing about an assistant, whatever they came through.

## Claude

*Settings → Connectors → Add custom connector*: the address, and under the advanced settings the client id and secret. Its
redirect address is `https://claude.ai/api/mcp/auth_callback`. Entra ID has no dynamic client registration, so the id has to be
entered. ([Claude's documentation](https://claude.com/docs/connectors/building/authentication.md),
[Entra ID's resource check](https://claude.com/docs/connectors/building/troubleshooting.md))

## Microsoft Copilot (Copilot Studio)

*Tools → Add a tool → Model Context Protocol*: the address, then *OAuth 2.0 → Manual*:

| Field | Value |
|---|---|
| Authorization URL | `https://login.microsoftonline.com/<tenant id>/oauth2/v2.0/authorize` |
| Token URL template, Refresh URL | `https://login.microsoftonline.com/<tenant id>/oauth2/v2.0/token` |
| Scopes | `https://<host>/mcp/access_as_user offline_access` |
| Client ID, Client secret | the app registration's |

Copilot Studio then shows its callback address: add it to the registration's redirect addresses.
([Microsoft's documentation](https://learn.microsoft.com/en-us/microsoft-copilot-studio/mcp-add-existing-server-to-agent))

## What is checked

* **[verified]** `McpTests` with the MCP SDK's client: the tools, the refusals by role, tokens shaped like Entra ID's (another
  API's is 401), and what a client without a token is told.
* **[unverified]** Claude and Copilot against a real directory: it needs the app registration and a public address.

To try it on your machine: `Workbook__Mcp__Enabled=true dotnet run --project net/Workbook.Host`, then
`claude mcp add --transport http workbook http://localhost:<port>/mcp`. Development signs every request in, so there is no
login.
