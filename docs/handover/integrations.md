# Integrations and dependencies

Every external system or service the application touches, what was checked here, and what Atos needs to test in a
downstream environment. Configuration details are in the [README](../../README.md) and the
[infrastructure guide](../../infra/README.md).

| Dependency | Direction and protocol | Configured by | Checked here | For Atos to test |
|---|---|---|---|---|
| Microsoft Graph (user directory) | Read, HTTPS. Looks up users by SID, mail nickname or SAM account name, with optional manager expansion | `GraphApi:ClientId`, `GraphApi:TenantId`, `GraphApi:Scopes`; `GraphApi:ClientSecret` for a client secret, otherwise a managed identity (`GraphApi:ManagedIdentityClientId` for a user-assigned one) | Client construction and query building by unit tests with mocked Graph. The readiness check was run and failed correctly with placeholder credentials | Real lookups of all three kinds with a real tenant, with and without `X-GetManager`. The identity needs the `User.Read.All` application permission with admin consent |
| Microsoft Entra ID (token validation) | Inbound, HTTPS. Bearer tokens validated by `AddMicrosoftIdentityWebApi` | `AzureAd:Instance`, `AzureAd:TenantId`, `AzureAd:ClientId`; role names `Authorization:PeopleReadRole` and `Authorization:PeopleAdminRole` | Anonymous and invalid-token requests are rejected (401). Identical role names stop start-up | Valid tokens: 200 with `People.Read`, 403 without it, admin routes only with `People.Admin`. App registration and role assignment are in `infra/entra` |
| Azure Key Vault | Read, HTTPS. Optional secrets source | `KeyVault:Uri` (empty means not used) | Not checked | Start-up with a real vault and the identity's secret-read permission |
| Azure Application Insights | Outbound, HTTPS. Telemetry | `ApplicationInsights:ConnectionString` or `APPLICATIONINSIGHTS_CONNECTION_STRING`; `Telemetry:ManagedIdentityClientId` | Not checked. The application ran with no connection string | Telemetry arrives in the real workspace |
| Calling applications (CORS) | Inbound, HTTPS from browsers. The documented consumer is `baqu` | `Cors:AllowedOrigins`. Empty means no origin is allowed | Not checked | Calls from each consumer's real origin, and a call from a non-listed origin is blocked |
| In-memory user cache | In process | None | Cache behaviour by unit tests (5) | Behaviour across multiple instances: each instance has its own cache. `POST /admin/purge-cache` clears only the instance that receives it |
| Container image parent | Build-time. `defradigital/dotnetcore` and `dotnetcore-development`, version `2.1.9-dotnet10.0` | `PARENT_VERSION` build argument | Not checked: the image build did not complete here | A full image build and run where the NuGet feed is reachable |

No database, file share, mail service or message queue is used.
