# Developer guide

For developers maintaining the Defra People API after its move to .NET 10, Entra ID bearer-token authentication and
Azure Container Apps. It describes the checked-in implementation; it is not proof of production readiness.

Start with the README for [local setup](../README.md#local-environment-setup), [endpoints](../README.md#api-endpoints)
and [containers](../README.md#containerisation). The [Operations notes](./Operations-Notes.md) hold the full
configuration reference and the [Consumer hand-off](./Consumer-Handoff.md) holds the contract callers see; this guide
links to them rather than repeating them. See the [operator guide](./operator-guide.md) for Azure deployment and
support.

## What changed

The [pre-migration design](./Tech-LLD-Before-Migration-People-API.md) describes the baseline.

| Area | Before | Now | What this means for maintenance |
|---|---|---|---|
| Runtime | .NET 8, zip publish | .NET 10 (`net10.0` in both projects), Defra parent-image container | Ship a rebuilt image. See [Dockerfile](../Dockerfile). |
| Caller authentication | Per-consumer `X-API-Key`, an admin key, keys stored in local `Keys/*.key` files | Entra ID bearer token with the `People.Read` or `People.Admin` app role | No API-key code, key files, master key or Data Protection write-back remain. `X-API-Key` is not read. |
| Admin routes | `generate-api-key`, `list-api-keys`, `refresh-api-keys`, `dump-cache`, `purge-cache` | `dump-cache` and `purge-cache` only | Consumers are onboarded in Entra, not through the API. |
| Audit log | Async write to a SQL `PeopleServiceLog` table | Async write through `ILogger` (console, and Application Insights when configured) | There is no database in the service. |
| Graph credential | Client secret | Client secret if `GraphApi:ClientSecret` is set, otherwise `DefaultAzureCredential` (managed identity in Azure) | Prefer the managed identity. |
| Configuration | `appsettings.json`, with write-back of protected values | Environment variables (`__` for `:`), User Secrets locally, optional Key Vault | `appsettings.json` is never written by the app. |
| Infrastructure and pipeline | None / zip artifact | Bicep in [infra](../infra/README.md); pipeline still builds and packages the zip only | See [Cautions](#cautions). |

## Where to work

Paths are relative to the repository root.

| Location | Responsibility |
|---|---|
| `defra-people-api/Program.cs` | The whole startup: Key Vault, Application Insights, authentication, authorization policies, services, health checks, CORS, Swagger, and the middleware order. |
| `defra-people-api/Endpoints` | One class per route (`GET`, `POST`), `Endpoints.cs` (registers them all) and `HealthChecks/Healthcheck.cs`. `EndpointLoggingExtension.cs` provides `WithApiLogging()`. |
| `defra-people-api/Services/Graph` | `GraphClientFactory`, `GraphService` (manager enrichment, request shape) and `Queries/` (one file per lookup). |
| `defra-people-api/Cache` | `UserCache`, the in-memory user cache (singleton). |
| `defra-people-api/Services/ApiLogger` | `ApiLoggerFilter`, `LogQueue`, `LogProcessingService` and `RequestBodyCaptureMiddleware`. |
| `defra-people-api/Services/ApplicationInsightsRegistration.cs` | Telemetry registration and its validation. |
| `defra-people-api/HealthChecks/GraphApiHealthCheck.cs` | The readiness check. |
| `defra-people-api/Entities` | `GraphApiConfig` and the audit `LogItem`. |
| `defra-people-api-tests` | xUnit and Moq tests, mirroring the source folders. |
| `infra` | Bicep, the Entra scripts and `Test-Templates.ps1`; see [infra/README.md](../infra/README.md). |
| `Dockerfile`, `dev-entrypoint.sh`, `azure-pipelines.yaml` | Image build, development-stage entrypoint (`dotnet watch`), CI. |

`defra-people-api/update-permissions.ps1` is an IIS leftover (it sets file permissions for `IIS AppPool\People-API`).
Nothing in the container, Bicep or pipeline uses it.

## Endpoints

The contract callers rely on is in the [Consumer hand-off](./Consumer-Handoff.md). Implementation notes:

| Route | Policy | Notes |
|---|---|---|
| `GET /` | anonymous | Returns `Hello World!`. |
| `GET /getusers/by-sid/{id}` | `PeopleRead` | Filters Graph on `employeeId eq '{id}'`, not on a SID property. |
| `GET /getusers/by-mailnickname/{id}` | `PeopleRead` | Filters on `mailNickname`. |
| `GET /getusers/by-samaccount/{id}` | `PeopleRead` | Filters on `onPremisesSamAccountName`. |
| `GET /admin/dump-cache` | `PeopleAdmin` | Returns Id, DisplayName, EmployeeId, OnPremisesSamAccountName, MailNickname and UserPrincipalName of cached users. |
| `POST /admin/purge-cache` | `PeopleAdmin` | Clears the cache of the instance that receives the call. |
| `/health`, `/health/live`, `/health/ready` | anonymous | See the [operator guide](./operator-guide.md#health-and-monitoring). |

Each lookup and admin route requires a non-empty `X-State` header (otherwise 400 `State is required`) and echoes it on
success. `X-GetManager: true` (parsed with `bool.TryParse`) adds a manager lookup. A new route must be mapped in
`Endpoints.cs`, use `RequireAuthorization(...)` (the fallback policy already rejects anonymous callers, so a route
is anonymous only through an explicit `AllowAnonymous()`), and call `.WithApiLogging()` to be audited.

## Authentication and authorization

- **Token validation.** `AddMicrosoftIdentityWebApi` on the `AzureAd` section validates signature, issuer, audience
  and lifetime. There is no cookie, session or API-key path.
- **Policies.** `PeopleRead` accepts either role; `PeopleAdmin` accepts only the admin role. The role values come
  from `Authorization:PeopleReadRole` and `Authorization:PeopleAdminRole` (defaults `People.Read`, `People.Admin`).
  Startup throws if the two values are equal.
- **Fallback policy.** Any endpoint without its own policy requires an authenticated user. Unmapped routes
  therefore return 401, not 404 (see [validation.md](./handover/validation.md#findings-during-validation)).
- **Results.** 401 for a missing or invalid token, 403 for a valid token without the role
  ([Consumer hand-off](./Consumer-Handoff.md#contract)).
- **Consumer identity in logs.** `ApiLoggerFilter` takes the consumer from the `azp` claim, then `appid`, then the
  name identifier; the `X-User` header, when present, is recorded as the user.

The app registration and role assignments are scripted in
[New-PeopleApiEntraRegistration.ps1](../infra/entra/New-PeopleApiEntraRegistration.ps1) and
[Grant-PeopleApiRole.ps1](../infra/entra/Grant-PeopleApiRole.ps1); the steps are in the
[operator guide](./operator-guide.md#entra-registration-and-app-roles).

## Microsoft Graph integration

- **Client.** `GraphClientFactory.CreateClient()` builds a new `GraphServiceClient` per call. With
  `GraphApi:ClientSecret` set it uses `ClientSecretCredential` (`GraphApi:TenantId`, `ClientId`); with an empty secret
  it uses `DefaultAzureCredential`, honouring `GraphApi:ManagedIdentityClientId` for a user-assigned identity. Both
  target the Azure public cloud. `GraphApi:Scopes` defaults to `User.Read.All` only when the setting is absent
  (null), and `appsettings.json` ships an empty array.
- **Request shape.** `GraphService.ConfigureRequest` sends `ConsistencyLevel: eventual`, `$count=true` and a fixed
  `$select` (userPrincipalName, displayName, givenName, surname, employeeType, mail, officeLocation, employeeId,
  onPremisesSamAccountName, mailNickname, manager).
- **Manager.** With `X-GetManager: true` the request expands `manager($levels=1)`, and `EnrichManagerData` then
  fetches the manager's displayName, givenName, surname, userPrincipalName, mail and id into the manager's
  `AdditionalData`. A failed manager fetch is swallowed (`// TODO: continue?` in the source).
- **Cache.** Each lookup first asks `UserCache`; any hit is returned without calling Graph. Entries are added after
  a Graph call under the key `{EmployeeId}-{OnPremisesSamAccountName}-{MailNickname}`, and a lookup matches any
  `-`-separated part, so an identifier cached through one route can answer another. The cache has no expiry and is
  per instance, and the manager flag is not part of the key, so a cached user is returned as it was first stored.
- **Required permission.** The Graph identity needs the `User.Read.All` application permission with admin consent
  ([Operations notes](./Operations-Notes.md#managed-identity-for-microsoft-graph)).

## Configuration

The key reference, defaults and the `__` environment-variable rule are in the
[Operations notes](./Operations-Notes.md#configuration); local setup is in the
[README](../README.md#local-environment-setup) (`secrets.template.json` lists the keys to copy). Code-level behaviours
to know before adding a setting:

- `Program.cs` adds User Secrets only in Development.
- `KeyVault:Uri`, when not blank, calls `AddAzureKeyVault(uri, new DefaultAzureCredential())`. No managed-identity
  client ID is passed, so a user-assigned identity must be selected through the credential's own environment
  variables, not through a setting of this application.
- `ApplicationInsightsRegistration` reads `APPLICATIONINSIGHTS_CONNECTION_STRING` first, then
  `ApplicationInsights:ConnectionString`. No connection string means no telemetry and no error. A
  `Telemetry:ManagedIdentityClientId` that is blank, not a GUID, or set without a connection string stops startup.
- `Cors:AllowedOrigins` empty means the `ConfiguredOrigins` policy allows nothing.
- `Swagger:Enabled` defaults to Development-only. Outside Development it serves only the OpenAPI JSON; the Swagger UI
  is served only in Development (it is third-party content not assessed for accessibility). The Swagger middleware is
  registered ahead of authentication in `Program.cs`.
- Add new settings as environment variables and validate them at startup, as the role and telemetry settings do.

## Tests and verification boundaries

- **Run:** `dotnet test defra-people-api.sln -c Release` (the pipeline runs the same projects with coverage).
  The tests use xUnit and Moq, with no real Graph, Entra, Key Vault or Application Insights.
- **Last recorded result:** 49 tests, 49 passed, 0 skipped. `Endpoints\EndpointRoutingTests.cs` starts the real app
  in memory with `WebApplicationFactory<Program>` (`PeopleApiFactory`), a test sign-in scheme that reads roles from
  an `X-Test-Roles` header, and mocked Graph and cache. It covers anonymous, 401, 403, 400 and 200 paths for the
  root, health, get-by-SID, dump-cache and purge-cache routes (L3, closed). `Program` is exposed to the tests with
  `public partial class Program { }`. The by-mail-nickname and by-SAM-account routes are not covered.
- **Infrastructure checks:** `infra/Test-Templates.ps1` compiles the Bicep and runs negative tests; it does not log in
  to Azure (see [infra/README.md](../infra/README.md#local-checks)).
- **Not covered by tests or verification:** a real user lookup (all three kinds, with and without `X-GetManager`),
  authorization with a real Entra token, Key Vault, Application Insights ingestion, the container image build, the
  Bicep deployment and the deploy stages of the pipeline. See
  [known-limitations.md](./handover/known-limitations.md) and [integrations.md](./handover/integrations.md).
- **Keep the suite small.** Test our own behaviour (Graph request building, cache, audit filter, startup
  validation) at the lowest useful layer; do not test framework or library behaviour.

## Cautions

- **OData filter built from the route value.** The three queries interpolate `{id}` into the `$filter` string
  without escaping. Treat any change there as security-relevant.
- **Cache.** `UserCache` is a plain `Dictionary` held by a singleton, with no expiry. `Add` on an existing key throws and is
  logged as an error per user. Directory changes can stay invisible until `POST /admin/purge-cache` reaches the same
  instance or it restarts (known limitation L7).
- **Audit entries.** `LogProcessingService` drains the in-memory queue every 10 seconds, so entries not yet written
  are lost on an ungraceful stop. Each entry records route and query values, the request body for POST/PUT/PATCH and the
  serialised response (see `ApiLoggerFilter`), so it can carry personal data into Application Insights.
- **Readiness calls Graph.** `/health/ready` runs a `Users` request (`$top=1`) with a newly built client each time
  it is probed.
- **`Grant-PeopleApiRole.ps1` only accepts `People.Read` and `People.Admin`** (`ValidateSet`). If an environment uses
  other role values, edit the script's `ValidateSet`.
- **Documentation (L6, fixed):** the README now says the development stage restores and publishes but does not run the
  tests, and the stray `# This is Test` line is removed.
- **Dependencies.** The `Microsoft.Bcl.Cryptography` advisory (GHSA-jhxf-6qff-p2jg, NU1903) is fixed by a direct reference to 10.0.16 (L2, closed).
- **Image build.** The `Dockerfile` has not been built end to end (L1); the `production` stage is the last stage and
  therefore the default target.
- **Pipeline.** `azure-pipelines.yaml` builds, tests and zip-publishes; the `DeployToNonProd` and `DeployToProd` stages only
  echo, and it does not build the container image or pass `BUILD_VERSION`, `VCS_REF` or `BUILD_DATE` (L5).
- **Accessibility.** The service has no user interface; see the [assessment scope](./accessibility/assessment-scope.md).
