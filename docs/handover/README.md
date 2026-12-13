# Handover package: Defra People API

This folder is the evidence for the agreed Definition of Done (DoD). The DoD is scoped ("where technically feasible",
"available", "preliminary"), and each status is measured against its wording. What is beyond the development
environment, or belongs to a downstream team, is listed as an open item rather than left out.

Status values: `Met`, `Met, with open items`, `Not met`.

| # | Criterion | Status | Evidence and notes | Open items |
|---|---|---|---|---|
| 1 | Code modernization | Met | Repository `DEFRA/people-api`, branch `02-cloud-readiness`. .NET 10 minimal API that looks up users through Microsoft Graph, with Entra ID bearer-token authorization, managed-identity access to Graph, Key Vault and Application Insights configuration, Bicep infrastructure in [infra](../../infra/README.md), and a Defra-standard multi-stage Dockerfile. Guides: [README](../../README.md), [Consumer hand-off](../Consumer-Handoff.md), [Operations notes](../Operations-Notes.md). | None |
| 2 | Build validation | Met, with open items | Release build of `defra-people-api.sln` succeeded with 0 errors and 0 warnings (the earlier NU1903 advisory was fixed by pinning `Microsoft.Bcl.Cryptography` to 10.0.16). The container image build could not be completed in the development environment because the container could not reach the NuGet feed. See [validation.md](./validation.md). The DoD says "compiles and builds successfully"; the code compiles and builds, the image build is open. | Image build (L1) |
| 3 | Unit testing | Met | 49 tests: 49 passed, 0 failed, 0 skipped. Includes 12 in-memory endpoint tests using `WebApplicationFactory`. See [validation.md](./validation.md). | None |
| 4 | Functional validation | Met, with open items | 7 smoke tests against the running application (S1 to S7). They cover start-up, anonymous and health endpoints, authorization on every protected route, and the start-up configuration guard. The primary function, user lookup, was not exercised end to end because it needs real Graph and real Entra tokens. It is covered by unit tests of the Graph service and cache. DoD qualifier relied on: "where technically feasible". See [validation.md](./validation.md). | Real user lookup (L4) |
| 5 | System validation | Met | The application was started in the Development environment from the Release build and answered requests. DoD qualifier relied on: "within the available development environment" and "preliminary". See [validation.md](./validation.md). | None |
| 6 | Dependencies and integrations | Met, with open items | Seven dependencies are documented in [integrations.md](./integrations.md). Graph, Entra ID, Key Vault and Application Insights need a downstream environment. DoD qualifier relied on: "Integrations requiring downstream environments or third-party systems are documented for Atos testing". | Downstream tests in [integrations.md](./integrations.md) |
| 7 | Accessibility | Met | The application has no user interface (JSON API; the Swagger UI is served only in Development). DoD qualifier relied on: "Applicable UI changes". No scan was run and there is no percentage. See [assessment scope](../accessibility/assessment-scope.md). | None; re-assess if a UI is added |
| 8 | Defect handling | Met, with open items | See [known-limitations.md](./known-limitations.md). | Items L1 to L8 in known-limitations.md |
| 9 | Handover package | Met | This folder, plus the [README](../../README.md), [Consumer hand-off](../Consumer-Handoff.md), [Operations notes](../Operations-Notes.md), [design document](../Tech-LLD-Before-Migration-People-API.md) and [infrastructure guide](../../infra/README.md). | None |
| 10 | Version identification | Met | The delivered code is the commit at the tip of branch `02-cloud-readiness`; its SHA is given in the handover message. The build command that stamps the commit into the image labels is in [validation.md](./validation.md). | None |

## How to read this package

1. Start with this table, then [validation.md](./validation.md) for what was run.
2. Use [integrations.md](./integrations.md) as the test list for downstream environments.
3. Use [known-limitations.md](./known-limitations.md) for what is open and who owns it.
