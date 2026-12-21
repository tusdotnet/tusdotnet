# tusdotnet test setup

This folder contains the shared HTTP test suite for tusdotnet. The same test files are used to
verify every way tusdotnet can be hosted:

| Project | Integration | Target frameworks |
|---|---|---|
| `tusdotnet.tests.shared` | Shared test sources (not run on its own) | - |
| `tusdotnet.tests.maptus` | `MapTus` (endpoint routing) | `netcoreapp3.1` - `net10.0` |
| `tusdotnet.tests.usetus` | `UseTus` (middleware) | `net452`, `netcoreapp2.1` - `net10.0` |
| `tusdotnet.tests.protocolhandler.controller` | `ITusProtocolHandler` in an MVC controller | `net6.0`, `net8.0`, `net10.0` |
| `tusdotnet.tests.protocolhandler.minimalapi` | `ITusProtocolHandler` in a minimal API endpoint | `net6.0`, `net8.0`, `net10.0` |

The test files exist only in this folder. Integration projects link them in through MSBuild
(`<Compile Include="..\tusdotnet.tests.shared\Tests\**\*.cs" Link="Shared\Tests\..." />`), so there
is no duplicated test code.

`tusdotnet.tests.shared` does not compile or run any tests by itself. Its `.cs` files are included
as `None` items so that they are visible in Solution Explorer under the project node.

## Running tests in Visual Studio

Tests are discovered and run from the integration projects. Every integration project always
includes its own integration-specific tests. The shared test suite is opt-in per project via the
MSBuild property `IncludeSharedTests`:

- `tusdotnet.tests.maptus` includes the shared suite by default (against `MapTus`).
- `tusdotnet.tests.usetus` includes the shared suite by default on target frameworks where
  `MapTus` does not exist (`net452`, `netcoreapp2.1`, `netcoreapp2.2`, `netcoreapp3.0`).
- The other integration projects do not include the shared suite by default.

This keeps local Visual Studio test runs fast without running the shared suite in every project
and target framework.

## Running the full matrix

`Source/run-tests.ps1` sets `IncludeSharedTests=true` (environment variable) so every integration
project compiles and runs the shared suite for all of its target frameworks. It also runs
`tusdotnet.integrationtests` for all of its target frameworks.

## Test infrastructure per integration

Each integration project provides the infrastructure that differs between integrations, most
notably a `TestServerFactory` in namespace `tusdotnet.test`:

- `tusdotnet.tests.maptus` has its own `TestServerFactory.cs` (`MapTus`).
- `tusdotnet.tests.usetus` has its own `TestServerFactory.cs` (`UseTus`, OWIN on `net452`).
- `tusdotnet.tests.protocolhandler.controller` and
  `tusdotnet.tests.protocolhandler.minimalapi` have their own `TestServerFactory.cs`.

Shared helpers (request builders, assertions, mock store helpers, test data attributes) live in
`Extensions/`, `Helpers/` and `Data/` in `tusdotnet.tests.shared` and are always compiled into every test
project. Shared test cases live in `Tests/`.

## Adding tests

- Integration-agnostic tests go in `Tests/` in this folder. They must only depend on
  `TestServerFactory` and the shared helpers, and will run against every integration when
  `IncludeSharedTests=true`.
- Integration-specific tests go in the `Tests/` folder of the relevant integration project.
- Tests that need a real Kestrel/HTTP server (instead of the in-memory `TestServer`) go in
  `tusdotnet.integrationtests`.
