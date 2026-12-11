# Known limitations and residual risks

Unresolved items and risks at handover. `Origin` says whether the item comes from the modernization, from the original
code, or from the environment. Every item from the modernization is either fixed or has a proposed disposition here.
The IDs are referenced from the open-items column of the README table.

| ID | Item | Origin | Impact | Proposed disposition |
|---|---|---|---|---|
| L1 | The container image build did not complete in the development environment: `dotnet restore` inside the container could not reach `api.nuget.org` (NU1301, SSL handshake failure). The Dockerfile itself, including the version, commit and date labels, is unproven end to end. | Environment | No image was produced and run here | Atos builds and runs the image where the NuGet feed is reachable, using the command in [validation.md](./validation.md), and checks the three `org.opencontainers.image.*` labels |
| L2 | `Microsoft.Bcl.Cryptography` 10.0.2 carries advisory GHSA-jhxf-6qff-p2jg (NU1903 build warning, both projects). | Modernization | Build warning; a dependency with a published advisory | Update the package to a fixed version, or record an accepted risk, before production |
| L3 | Six unit tests are skipped because they try to mock the sealed `WebApplication` type. | Original | Route registration has no passing unit test. The routes are covered by the smoke tests instead | Replace them with tests that use `WebApplicationFactory` |
| L4 | The primary function, user lookup, was not run end to end. It needs real Graph and real Entra tokens. | Environment | Role-based authorization with a valid token, the `X-State` header check and manager expansion are proved only by unit tests and code reading | Atos tests in a tenant, using the list in [integrations.md](./integrations.md) |
| L5 | The deploy stages of `azure-pipelines.yaml` only echo messages, and the Bicep in `infra/` has not been deployed or validated. | Modernization | No automated deployment yet | Replace the placeholders and run a what-if and a deployment in a non-production subscription. See [Operations notes](../Operations-Notes.md) |
| L6 | The `README.md` describes the development image stage as one that "restores, tests and publishes". It restores and publishes but does not run the tests. The README also ends with a stray line, "# This is Test". | Modernization | Misleading documentation | Correct both lines |
| L7 | The cache code sets no expiry, and the cache is per instance. Changes made in Entra can stay invisible until `POST /admin/purge-cache` is called on that instance or the instance restarts. | Original | Stale user data after a directory change | Agree a cache lifetime with the consumers, and decide how purge is run when there is more than one instance |
| L8 | The Swagger UI is off by default and can be turned on with `Swagger:Enabled`. If turned on in a deployed environment, the UI is third-party generated content and has not been assessed for accessibility. | Modernization | None while it stays off | Keep it off outside Development, or assess it first. See the [accessibility scope](../accessibility/assessment-scope.md) |
