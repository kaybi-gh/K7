# Developing

Day-to-day development. Architecture: [architecture.md](architecture.md). Setup and PRs: [CONTRIBUTING.md](../../CONTRIBUTING.md).

When you add or change a feature, also update **tests** and **documentation** (user / admin / `docs/dev` as relevant). See [CONTRIBUTING - Pull requests](../../CONTRIBUTING.md#pull-requests).

## DesignSystem

`src/Clients/DesignSystem` is a **Blazor Server catalog** of the shared UI library (branding, tokens, components, forms, settings, collections, media, players, dialogs, layout). It uses mock services - no K7 server required. Wide pages (forms, settings, collections, media, players) drop the 900px column so split settings, heroes, and virtual lists can lay out.

Pre-colored logo and symbol SVGs (the Branding page variants) live in [`branding/`](../../branding/).

```bash
dotnet run --project src/Clients/DesignSystem
# or via Aspire (service k7-design-system)
dotnet run --project src/Shared/Aspire/AppHost
```

Standalone URL: see `src/Clients/DesignSystem/Properties/launchSettings.json` (typically `https://localhost:61567`). Use the Dark / Light toggle in the catalog sidebar to check contrast.

### Adding or changing a shared component

1. Implement in `src/Clients/Shared/UI/Components/` (or `Dialogs/`, `Players/`) with the triad + localization. `K7GroupedList` is the searchable grouped catalog (notification parameters, rule fields).
2. Add a demo section on the matching DesignSystem page (`Pages/Components.razor`, `Forms.razor`, `Settings.razor`, `Collections.razor`, `Media.razor`, `Players.razor`, `Dialogs.razor`, ...) with a stable `id`.
3. If the type name starts with `K7`, add it to that section in `DesignCatalog.cs`. The home page lists uncatalogued `K7*` types via reflection, and the sidebar is generated from the same catalog.
4. Keep the sidebar entry in `DesignCatalog.cs` (do not hand-edit `Layout/DesignLayout.razor`).
5. If the component needs services, add a mock in `Mocks/MockServices.cs` and register it in `Program.cs`.
6. Run DesignSystem and confirm the home page no longer flags the component as missing.
7. Extend `Clients.DesignSystem.SmokeTests` only if new host DI is required for startup.

Visual rules and the public theme contract: [design.md](design.md).

## Localization

- Default `.resx` files are **French** (proper diacritics in values)
- English in `*.en.resx`
- Resource **keys** stay ASCII
- No hardcoded user-facing strings - use `IStringLocalizer`

Supported interface languages: `src/Shared/K7.Shared/SupportedLanguages.cs` (`fr`, `en`). Resources under `src/Clients/Shared/UI/Resources/...` and some under `src/Server/Web/Resources/`.

**Adding a string:** French default `.resx` -> English `*.en.resx` -> inject localizer -> spot-check both cultures.

**Adding a language:** extend `SupportedLanguages` and request localization registration; add `*.xx.resx` siblings.

## API (OpenAPI)

K7 generates an **OpenAPI 3.1** document for the server HTTP API.

| Item | Detail |
|---|---|
| Build output | `src/Server/Web/wwwroot/openapi/specification.json` (generated into `obj/` then copied, `OpenApiGenerateDocumentsOnBuild`) |
| Runtime static spec | `/openapi/specification.json` |
| Scalar UI | `/scalar` - **Development only** |

A normal `dotnet build` on `src/Server/Web` regenerates the document. Generation writes under `obj/` then copies into `wwwroot`. If the host still has the file mapped (Aspire debug restart) that copy is skipped and the previous spec stays until the next unlocked build. Prefer shared DTOs in `K7.Shared` for first-party clients. Automation uses API keys via `X-Api-Key` (native API) or OpenSubsonic `apiKey` on `/rest` - see [Configuration - Security](../pages/admin/reverse-proxy.md). OpenSubsonic facade: [Architecture](opensubsonic.md).

## Testing

Stack: **NUnit**, **AwesomeAssertions**, **NSubstitute**. Blazor component tests use **bUnit**. Naming: `{ClassUnderTest}Tests`, `{Method}_Should{Expected}_When{Condition}`.

New behavior should ship with tests in the matching project (unit, bUnit, functional, or integration). Prefer covering the happy path and important failure cases for Application handlers and critical UI.

### Test projects

| Project | What | CI |
|---|---|---|
| `Domain.UnitTests` / `Application.UnitTests` / `Import.UnitTests` | Unit | `build.yml` (fast) |
| `Clients.ComponentTests` | bUnit | fast |
| `Web.SmokeTests` / `Clients.DesignSystem.SmokeTests` | Smoke | fast |
| `Clients.MAUI.SmokeTests` | MAUI smoke | `build.yml` `maui-smoke` (Windows, after `build-and-test`, client changes only) |
| MAUI iOS compile | Sideload-shaped `net11.0-ios` build | `build.yml` `maui-ios-smoke` (macOS, after `build-and-test`, client changes only) |
| `Application.FunctionalTests` / `Infrastructure.IntegrationTests` | HTTP + EF | `build.yml` `integration` (after `build-and-test`) |
| `Tests.Helpers` | Factories, Testcontainers | referenced |

[`K7.CI.slnf`](../../K7.CI.slnf) is the **fast CI** filter (excludes MAUI, Aspire AppHost, functional and integration tests).

```bash
dotnet test
dotnet test tests/Application.UnitTests/Application.UnitTests.csproj
dotnet test --filter "FullyQualifiedName~CreateLibrary"
dotnet test K7.CI.slnf
```

Functional/integration tests need **Docker** (Testcontainers.PostgreSQL + Respawn). Without Docker, unit and bUnit projects still run.

`build.yml` runs `build-and-test` first (restore, vulnerable-package check, Release build of `K7.CI.slnf`, fast tests). `maui-smoke`, `maui-ios-smoke`, integration tests, CodeQL, and `publish-image` start only if that job succeeds.

`maui-smoke` and `maui-ios-smoke` are skipped when no changed file can reach the MAUI client. `build-and-test` compares the pushed range (or the PR base and head) and keeps both jobs for `src/Clients/**`, `src/Shared/**`, `src/Server/Domain/**` (`K7.Shared` references Domain), `tests/Clients.MAUI.SmokeTests/**`, `Directory.*.props`, `global.json`, `NuGet.config`, `.config/**` and `build.yml` itself. A change limited to Application, Infrastructure or `Server/Web` cannot change what the MAUI client compiles, so it skips them. Manual runs, new branches, a failed comparison and diffs of 300 files or more always run them. Add a path to the `Detect client changes` step when the client starts to depend on a new folder.

CodeQL on push and PR uses `build-mode: none` (no compilation). The weekly schedule in [`codeql.yml`](../../.github/workflows/codeql.yml) still compiles the solution under the tracer and uploads under the `/language:csharp-traced` category. A manual `workflow_dispatch` uses `build-mode: none`.

If branch protection requires status checks, use the names under the **Build** workflow (`build-and-test`, `maui-smoke`, `maui-ios-smoke`, `Integration tests / integration`, `CodeQL / Analyze (csharp)`, `publish-image`). The old standalone **Integration Tests** and **CodeQL** PR checks no longer run on push/PR.

## PR client builds

Pull requests do not build installable clients. Release assets still come from [client-release](releasing.md). To hand someone a build of a PR, run [`.github/workflows/client-pr.yml`](../../.github/workflows/client-pr.yml). It checks out that PR head (forks included) and comments download links on the PR. Pick any of Android, Windows, Linux, and iOS. Mac Catalyst is not built.

Write access is required. Two ways:

- Actions -> **PR client builds** -> Run workflow. Enter the PR number and tick the clients.
- Comment on the PR, command alone on the first line: `/build-clients android windows` (`linux`, `ios`, or `all`).

The workflow definition used for a comment is the one on the default branch. `workflow_dispatch` can run from a branch that already contains the file, and still checks out the PR you name. A new request for the same PR cancels the previous run. Artifacts expire after 14 days and need a signed-in GitHub account. GitHub wraps each download in a zip. The Android APK is re-signed with the release keystore after the build, in a job that does not run PR code, so it can update an installed K7. Its `versionCode` is the release code for that `Version` plus 1, then 2, and so on for each later Android build of the same PR (max 99). The next patch release is 100 above the release code, so it still installs over those PR builds. Another PR of the same version has its own count. Publish flags match `client-release.yml`. Update both when those flags change.

## Dependency updates

K7 uses **[Renovate](https://docs.renovatebot.com/)** (self-hosted via GitHub Actions), not Dependabot version updates. Config: [`renovate.json`](../../renovate.json). Workflow: [`.github/workflows/renovate.yml`](../../.github/workflows/renovate.yml) (every 6 hours + `workflow_dispatch`). The cron is the only schedule: the job runs Renovate with `at any time`, because GitHub often starts scheduled jobs hours late and a Renovate time window would then skip the run.

Renovate groups only packages that must bump together (OpenIddict, OpenTelemetry, SkiaSharp, LibVLC, SQLite natives, Google Play Services, Microsoft runtime minors including `dotnet-ef`, Microsoft MAUI). The Microsoft 11.0.x runtime group is intentional: with `CentralPackageTransitivePinningEnabled`, splitting EF Core from Extensions/AspNetCore causes NU1109. MAUI stays in its own group (`11.0.x`-style versions). Everything else gets its own PR so one breaking bump cannot block the rest. Majors for `Microsoft.OpenApi` (4.x is incompatible with `Microsoft.AspNetCore.OpenApi` 11) are disabled.

`Directory.Packages.props` also pins some transitive packages (`Azure.Identity`, `System.Drawing.Common`, `SSH.NET`) to patched versions. CI fails `dotnet list package --vulnerable` if those pins are removed.

A bump of a .NET package the client UI uses needs the [Android NativeAOT check](releasing.md#android-nativeaot-check) before merge: the build does not catch missing NativeAOT metadata. The **Android NativeAOT check** workflow runs it on an emulator for every PR that changes client code or the version of a package the clients reference. When it fails, its job summary lists the entries to add to `NativeAot.rd.xml`.

### Automerge

Renovate merges minor, patch and digest updates by itself (squash), never majors:

- only when every check on the PR is green, and for minor and patch updates only 3 days after the release (`minimumReleaseAge`), so a release pulled the next day never lands. Digest updates (same tag, rebuilt image, such as `postgres:18-alpine`) skip that delay: a digest often has no release timestamp, and Renovate would then hold it forever;
- on its next run, not when CI finishes: `platformAutomerge` is off because `main` has no required status checks, and GitHub native auto-merge would then merge before CI ends. Hence a run every 6 hours;
- without rebasing a branch that is only behind `main` (`rebaseWhen: conflicted`). Rebasing on every push to `main` restarts CI, so each run found the checks pending and never merged. `main` does not require an up-to-date branch, so the squash merge still lands. Renovate rebases only on a conflict, or when you tick the rebase box on the PR;
- for NuGet packages the clients use, only once the **Android NativeAOT check** is green: Renovate waits for every check on the PR, and that check tours the app for any bump of a package a client project references (a server or test package skips it, see [the check](releasing.md#in-ci)). The check does not reach Cast (`Xamarin.GooglePlayServices.*`), LibVLC playback, the Windows audio stack (`NAudio`, `SharpDX`) or the browser sign-in (OpenIddict), so those packages never automerge. Android Auto has no package of its own. A group merges only when every package in it may automerge.

Add a client package the check cannot reach to that list in `renovate.json`. Automerged commits land on `main` on GitHub: pull before pushing local work.

Commit messages use `chore(deps): bump <package> to vX.Y.Z`. Renovate always writes **one commit per PR** (it force-pushes that single commit when it rebases). Isolated per-package history therefore comes from ungrouped PRs, not from multiple commits inside a grouped PR.

The job installs the `maui-android` workload on the runner so NuGet restore works for MAUI, including `android-arm` (Fire Stick / 32-bit).

Renovate pushes and opens PRs with a **GitHub App** installation token, so its PRs start **Build** through `pull_request` like any other PR. Setup, once:

1. Create a GitHub App owned by the repository owner. No webhook. Repository permissions: Contents, Issues, Pull requests, Workflows and Commit statuses read and write; Checks and Dependabot alerts read (automerge reads the checks, vulnerability alerts read the Dependabot alerts). Commit statuses must be write: Renovate sets `renovate/stability-days` on each branch, and without it every run aborts after the first branch with "Repository has changed during renovation".
2. Install it on this repository only.
3. Add the repository **variable** `RENOVATE_APP_CLIENT_ID` (the app's client ID) and the repository **secret** `RENOVATE_APP_PRIVATE_KEY` (a private key generated for the app).

The Workflows permission lets Renovate update files under `.github/workflows`, which `GITHUB_TOKEN` cannot do.

Without the variable, the job falls back to the workflow `GITHUB_TOKEN`. Repo **Settings -> Actions -> General** must then allow Actions to create pull requests. GitHub holds the `pull_request` runs of a `GITHUB_TOKEN` PR until a maintainer approves them, so the fallback dispatches **Build** on any `renovate/*` head that still has no check runs. Those checks are attached to the commit and do not show in the PR check list.

`RENOVATE_IGNORE_PR_AUTHOR` is set so Renovate keeps managing PRs opened under the previous identity. `renovate/**` is not a `push` trigger of `build.yml`: the PR run already covers those branches.

Run **Actions -> Renovate -> Run workflow** once to verify after changing Renovate config. Pick the `debug` log level there when a run stops early (for example on "Repository has changed during renovation"): `info` does not say why.

You can still enable **Dependabot alerts** (security advisories) in GitHub Settings without Dependabot version-update PRs.

Close or merge any leftover open Dependabot PRs so they do not compete with Renovate.
