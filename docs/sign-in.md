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
5. *App roles*: `admin`, `worker` and `it` (sets how many test runs a version needs and whether a tester may release it, W-45, W-46, and
   the technical settings, W-47), for users and groups. Assign them under *Enterprise applications → Users and groups*.
6. *Token configuration* (or the manifest): optional claims of the **access** token. The first two are for the release, the others for
   the people's names. The last three need the Graph permission `profile`, `email` the permission `email`; the portal offers to add them.

   ```json
   "optionalClaims": { "accessToken": [ { "name": "auth_time" }, { "name": "amr" }, { "name": "email" },
     { "name": "upn" }, { "name": "given_name" }, { "name": "family_name" } ] }
   ```

No secret is needed: the app is a public client with PKCE.

## Releasing a version

A release asks for a sign-in of the last five minutes with a second factor: a hardware key or Windows Hello (`hwk`), or the
directory's multi-factor sign-in (`mfa`). Otherwise the page offers *Sign in again*, or a **code by e-mail**: six digits to the
address the directory names, good for five minutes, for this one checklist and this one person.

* Entra ID writes `mfa` only after it asked for a second factor. A **Conditional Access** policy that requires MFA for Workbook makes it
  ask; without one, *Sign in again* brings the same sign-in back and only the code helps.
* Without `auth_time` in the token, signing in again can't help either: the page offers the code alone.
* The code needs a mail server. IT enters it under *Technical settings* and sends a test e-mail. A deployment can set it instead
  (`Tarol__Mail__Host`, `Port`, `From`, `FromName`, `User`, `Password`, `Tls`); then the page only shows it. Port 465 isn't supported: use
  587 with STARTTLS.

## Who somebody is

Workbook records who did something by the directory's id. Beside it, Tarol keeps each person's name, user name, e-mail address, first and
last name, brought up to date by their own requests.

* The audit trail, in the app and in the PDF, and the records show the **name**. A PDF names people as they are known when it is made.
* The user name and the addresses are readable for admins and IT only, over the API (`GET /api/users`). They are encrypted in the database.
* A person is **forgotten** 365 days after their last request: the entry goes, and its key with it, so a backup doesn't bring it
  back. The records then show the id again. IT changes the number under *Technical settings* (0: never); a lower one takes effect with the
  next daily run.
* What somebody typed as *Your name* on a run is part of the run and stays.

*Technical settings* also shows work that got stuck and the lists' versions. Exporting or erasing one person's data isn't built in Workbook, so
the tab *Data subject* finds nothing.

## What people see

* Signed out, Microsoft's sign-in opens by itself. When it refuses, a page says why, with a button to try again.
* An account without `admin`, `worker` or `it` is told to ask for a role, and sees nothing else.
* The name and *Sign out* are at the foot of the menu. *Your name* on a new checklist starts with the signed-in name and can be
  changed.
* When a sign-in runs out while somebody works, the page stays as it is. Answers are kept on the phone and sent after
  *Sign in again*. An admin is asked before leaving unsaved text.
* Signing out with unsent answers asks first; they stay on that phone for that person.

## Before switching it on where there is data

The directory becomes the tenant. What was entered as the test user stays in the store under the test tenant and **is not
shown** after the switch; the example data is not loaded into a store that holds data either. Moving data is not built.

## What is checked

**[verified]** against a fake Entra ID in the browser (`ui/e2e/signin.spec.ts`) and, on the host, with tokens shaped like Entra
ID's (`McpTests`). The release's code and the names: `PeopleTests`, `PeopleStorageTests` (PostgreSQL) and `ui/e2e/testing.spec.ts` with a stand-in mail server.
**[unverified]** against a real directory and a real mail server, `auth_time` and `amr` in its tokens included.
