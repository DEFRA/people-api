# Validation

What was run, with what result, and what was not.

## Environment

| Item | Value |
|---|---|
| Machine | Windows development machine |
| Tools | .NET SDK 11.0.101 building the `net10.0` target (SDKs 8.0.428, 10.0.405 and 11.0.101 installed); Docker 29.10.1; git 2.56.1 |
| Database or other backing service | None. The application has no database. Microsoft Graph and Entra ID were not reachable; the smoke tests used placeholder configuration values |
| Source | Branch `02-cloud-readiness`; the delivered version is the commit at the tip of that branch |

## Build and unit tests (criteria 2 and 3)

| Check | Command | Result |
|---|---|---|
| Build | `dotnet build defra-people-api.sln -c Release` | Succeeded: 0 errors, 0 warnings. Before the fix there were 4 NU1903 warnings for `Microsoft.Bcl.Cryptography` 10.0.2; it is now pinned to 10.0.16 and `dotnet list package --include-transitive --vulnerable` reports none |
| Unit tests | `dotnet test defra-people-api.sln -c Release --no-build` | 49 total: 49 passed, 0 failed, 0 skipped (2 s) |
| Container image | `docker build --target production -t defra-people-api:<version> --build-arg BUILD_VERSION=<version> --build-arg VCS_REF=$(git rev-parse HEAD) --build-arg BUILD_DATE=$(Get-Date -AsUTC -Format s)Z -f Dockerfile .` | **Not completed.** The build stopped at `dotnet restore` inside the container with NU1301 (SSL handshake failure reaching `api.nuget.org`) on two attempts. The Dockerfile maps the three build arguments to `org.opencontainers.image.version`, `revision` and `created`. That label syntax was checked on a minimal image and produced the expected three labels; the full image was not built |

Skipped tests: none. Six placeholder tests that mocked the sealed `WebApplication` were replaced by 12 in-memory endpoint tests (`EndpointRoutingTests.cs`, `WebApplicationFactory<Program>`). The routes are also exercised for real by smoke tests S1 to S6.

## Smoke tests (criteria 4 and 5)

Run on the development machine, against the Release build of the delivered commit started with
`dotnet run -c Release --no-build` in the Development environment on `http://127.0.0.1:5290`. Entra and Graph values
were placeholders, so nothing reached a real tenant.

| # | Smoke test | Result | Evidence |
|---|---|---|---|
| S1 | The application starts and the anonymous root answers | Passed | `GET /` returned 200 `Hello World!` |
| S2 | Liveness check | Passed | `GET /health/live` returned 200 `Healthy` |
| S3 | Readiness reports the Graph dependency honestly | Passed | `GET /health/ready` and `GET /health` returned 503 `Unhealthy`, with the `graph_api` entry failing on `ClientSecretCredential authentication failed`. This is the correct result with placeholder credentials |
| S4 | User lookup routes reject anonymous callers | Passed | `GET /getusers/by-sid/x` and `/getusers/by-samaccount/x` returned 401 |
| S5 | Admin routes reject anonymous callers | Passed | `GET /admin/dump-cache` and `POST /admin/purge-cache` returned 401 |
| S6 | Invalid tokens are rejected | Passed | A request with `Authorization: Bearer garbage` returned 401 |
| S7 | Start-up fails when the read and admin roles are identical | Passed | With `Authorization:PeopleReadRole` equal to `PeopleAdminRole`, start-up threw `InvalidOperationException: ... must be distinct Entra app-role values` |

What these runs did not prove: the user lookup itself (the primary function), role-based authorization with a valid
token (403 for a caller without the role, 200 for one with it), the `X-State` header check (400 without it) and the
manager expansion. All of them sit behind a valid Entra token and a real Graph call. The Graph service, Graph client
factory, query construction and cache are covered by unit tests with mocked Graph; the Graph call itself is for Atos to
test (see [integrations.md](./integrations.md)).

## Findings during validation

- With Swagger disabled (the default in `appsettings.json`), unmapped routes such as `/swagger/index.html` return 401, not 404, because the fallback authorization policy requires a signed-in caller. No page is served.

## Not run here

- The container image build (see above).
- Any call to real Microsoft Graph, Entra ID, Key Vault or Application Insights.
- The Bicep infrastructure and the deploy stages of `azure-pipelines.yaml` (the deploy stages only echo messages).

These are carried to [integrations.md](./integrations.md) and [known-limitations.md](./known-limitations.md).
