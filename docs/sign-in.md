# Signing in with Microsoft Entra ID

Workbook signs people in with Entra ID when `Workbook:EntraId` is configured (W-42); without it nothing changes: Development
and the test site sign every request in themselves. The app asks the host at start (`GET /api/sign-in`), so one image does both.

| Setting | Value |
|---|---|
| `Workbook:EntraId:TenantId` | the directory (tenant) id |
| `Workbook:EntraId:ClientId` | the app registration's client id |
| `Workbook:EntraId:ApiScope` | only when the scope isn't `api://<client id>/access_as_user` |

In a container a colon is two underscores: `Workbook__EntraId__TenantId`.

## The app registration

1. *App registrations → New registration*, single tenant.
2. *Authentication*, platform **Single-page application**: the redirect address `https://<host>/`, with the slash. It is the only
   one, whatever page somebody opens.
3. *Manifest*: `requestedAccessTokenVersion` is `2`.
4. *Expose an API*: the Application ID URI `api://<client id>` with the scope `access_as_user`.
5. *App roles*: `admin`, `worker` and `it` (sets how many test runs a version needs and whether a tester may release it, W-45, W-46), for users and groups. Assign them under *Enterprise applications → Users and groups*.

No secret is needed: the app is a public client with PKCE.

## What people see

* Signed out, Microsoft's sign-in opens by itself. When it refuses, a page says why, with a button to try again.
* An account without `admin`, `worker` or `it` is told to ask for a role, and sees nothing else.
* The name and *Sign out* are at the foot of the menu. *Your name* on a new checklist starts with the signed-in name and can be
  changed.
* A checklist's history names people as their token says (`name`, else `preferred_username`), from their first request on;
  somebody whose token says neither is shown by their id.
* When a sign-in runs out while somebody works, the page stays as it is. Answers are kept on the phone and sent after
  *Sign in again*. An admin is asked before leaving unsaved text.
* Signing out with unsent answers asks first; they stay on that phone for that person.

## Before switching it on where there is data

The directory becomes the tenant. What was entered as the test user stays in the store under the test tenant and **is not
shown** after the switch; the example data is not loaded into a store that holds data either. Moving data is not built.

## What is checked

**[verified]** against a fake Entra ID in the browser (`ui/e2e/signin.spec.ts`) and, on the host, with tokens shaped like Entra
ID's (`McpTests`). **[unverified]** against a real directory.
