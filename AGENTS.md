# K7 - Agent Instructions

Consolidated from `.github/copilot-instructions.md` and [docs/](docs/README.md).
Source of truth for Copilot remains in `.github/`; this file is the Cursor equivalent.

Human docs: [docs/README.md](docs/README.md). Setup and PRs: [CONTRIBUTING.md](CONTRIBUTING.md).

## Project

K7 is a self-hosted media server (music, movies, TV shows). .NET 11, C# 15, `TreatWarningsAsErrors`, nullable enabled, implicit usings, file-scoped namespaces.

## Architecture

Clean Architecture: **Domain -> Application -> Infrastructure -> Web (host)**.

| Project | Namespace | Role | May reference |
|---|---|---|---|
| `Server/Domain` | `K7.Server.Domain` | Entities, value objects, enums, events, interfaces | Nothing |
| `Server/Application` | `K7.Server.Application` | Use cases (CQRS), MediatR handlers, FluentValidation | Domain |
| `Server/Infrastructure/*` | `K7.Server.Infrastructure.*` | EF Core, filesystem, media processing | Domain, Application |
| `Server/Web` | `K7.Server.Web` | ASP.NET Core host, Minimal APIs, SignalR | All server layers |
| `Shared/K7.Shared` | `K7.Shared` | DTOs, constants | Domain (enums + `nameof` only) |
| `Clients/Shared` | `K7.Clients.Shared` | Services, models, interfaces | K7.Shared |
| `Clients/Shared/UI` | `K7.Clients.Shared.UI` | Pages, layouts, K7 components | Clients.Shared |
| `Clients/Web` / `Clients/MAUI` | ... | WASM / MAUI hosts | Shared + Shared.UI |
| `Clients/DesignSystem` | `K7.Clients.DesignSystem` | UI component catalog | Shared.UI |

Detail: [docs/dev/architecture.md](docs/dev/architecture.md).

## Code Style (all C#)

- Use `var` everywhere.
- File-scoped namespaces (enforced).
- Private fields: `_camelCase`. No `s_` prefix for static fields.
- Explicit accessibility modifiers on all members.
- Element ordering: fields -> constructors -> delegates -> events -> properties -> methods.
- Always forward `CancellationToken`. Last parameter. Public methods: `CancellationToken cancellationToken = default`.
- Prefer pattern matching (`is null`, `is not null`) over `== null`.
- Prefer `field` keyword (C# 14) over manual backing fields in properties.
- Structured logging only: `_logger.LogX("message {Param}", param)`. Never use `$""` interpolation.
- No em dashes, curly quotes, ellipsis, or other non-ASCII punctuation in code, comments, or documentation. Use plain ASCII: `-`, `...`, `"`, `'`.
- Run `dotnet format` to auto-fix formatting. See `.editorconfig`.

## CQRS / MediatR

Feature folder: `Features/{Feature}/Commands/{Name}/{Name}.cs` and `Features/{Feature}/Queries/{Name}/{Name}.cs`.
Request record + handler class live in the **same file**. Validators in `{Name}CommandValidator.cs`.
Domain event handlers in `Features/{Feature}/EventHandlers/`.

Pipeline behaviors (order): Validation -> Authorization -> UnhandledException -> Performance.

## Error Handling

Exception-based. Handlers throw typed exceptions; `CustomExceptionHandler` maps them to `ProblemDetails`:
- `ValidationException` -> 400
- `ForbiddenAccessException` -> 403
- `NotFoundException` -> 404

No `Result<T>` wrapper pattern.

## Key Patterns

- **DI**: Each layer has a `DependencyInjection.cs` with `AddXxxServices()` extension methods.
- **DTO mapping**: Extension methods in `Application/Common/Mappings/`. No AutoMapper.
- **Endpoints**: Minimal API in `Server/Web/Endpoints/`, thin; delegate to `ISender`.
- **Database**: EF Core multi-provider (Postgres + Sqlite). Never call `BuildServiceProvider()` during DI registration.
- **Domain entities**: Inherit `BaseEntity`, raise events via `AddDomainEvent()`.
- **Changes**: update tests and docs (`docs/pages` in English and French, `docs/dev`) when behavior or public surfaces change. New shared UI components need a DesignSystem demo - [docs/dev/developing.md](docs/dev/developing.md#designsystem).

## Domain / Application / Infrastructure

- Domain: zero dependencies; events via `AddDomainEvent()`. Service contracts in Domain; `IApplicationDbContext` in Application.
- Application: commands/queries as above; queries use `AsNoTracking()`; data via `IApplicationDbContext`.
- Infrastructure: `IEntityTypeConfiguration<T>` under `Database/Context/Data/Configurations/`; migrations for **both** Postgres and Sqlite.

## Blazor UI (`src/Clients/**`)

| Area | Path |
|---|---|
| Pages | `Clients/Shared/UI/Pages/` |
| Layouts | `Clients/Shared/UI/Layout/` |
| Components | `Clients/Shared/UI/Components/` |
| Services | `Clients/Shared/Services/` |
| MAUI-only | `Clients/MAUI/` |
| Catalog | `Clients/DesignSystem/` |

**Triad:** `.razor` + `.razor.cs` + optional `.razor.css`. K7 component library only in pages (no third-party UI kits). Tokens / ThemeService; no hardcoded colors or inline styles. Localization mandatory (`IStringLocalizer` + `.resx`; French default, `*.en.resx` English; keys ASCII). Design constraints: [docs/dev/design.md](docs/dev/design.md).

## Testing (`tests/**`)

NUnit, AwesomeAssertions, NSubstitute; bUnit for critical components. Naming: `{ClassUnderTest}Tests`, `{Method}_Should{Expected}_When{Condition}`. Full project list and CI filters: [docs/dev/developing.md](docs/dev/developing.md#testing).

## Git Conventions

Conventional Commits: `type(scope): description`. Types: `feat`, `fix`, `refactor`, `perf`, `style`, `docs`, `test`, `chore`, `ci`, `build`.
Description in lowercase, no period at end. Subject line only - no commit body or multi-line description.
Never amend a pushed commit.

## Common Commands

```bash
dotnet run --project src/Shared/Aspire/AppHost   # Dev (Postgres, pgAdmin, DesignSystem, site, dashboard)
dotnet build -tl
dotnet test
dotnet format
```

## Linux Flatpak from this Windows machine

Do this when asked to generate, rebuild, or test a Flatpak. Do not invent another path.

- This host cannot run `flatpak` or `flatpak-builder`. Do not call `bash` from PowerShell: the `bash` on PATH is a broken WSL relay.
- Publish on Windows, then pack inside a privileged Ubuntu container. Version comes from `Directory.Build.props`.

```bash
dotnet publish src/Clients/MAUI/K7.Clients.MAUI.csproj -f net11.0 -c Release -r linux-x64 --self-contained true -p:K7PublishPlatform=linux -p:Version=VERSION -o artifacts/k7-linux
```

- The TFM is plain `net11.0` with `-p:K7PublishPlatform=linux`. A MAUI mobile TFM is the wrong publish.
- Restore LibMan in `src/Clients/Shared/UI` (`dotnet tool restore` then `dotnet tool run libman -- restore`) before publish when `wwwroot/dist` is missing.
- `src/Clients/MAUI/libvlc/linux-x64/libvlc.so.12` must exist. If it does not, run `tools/linux/bundle-libvlc.sh` inside the container. Do not pass `K7_FLATPAK_ALLOW_NO_VLC`.
- Container: `docker run -d --name k7-flatpak --privileged -v "C:\Users\Kaybi\Documents\Workspace\K7:/src" -w /src ubuntu:24.04 sleep infinity`
- Scripts copied into the container must be UTF-8 without BOM and LF. Windows PowerShell 5 has no `utf8NoBOM`. Write the file from Python (`newline='\n'`) or .NET, then `docker cp`. Do not pipe a PowerShell here-string into `bash`.
- Inside the container, as root, `flatpak --user` needs `XDG_RUNTIME_DIR=/tmp/runtime-root` (mode 700) and `dbus-daemon --session --address=unix:path=/tmp/dbus-session.sock`. Install `flatpak`, `flatpak-builder`, `ca-certificates`, and `dbus`. Then install `org.gnome.Platform//49` and `org.gnome.Sdk//49` from Flathub. A new container downloads them again. They are not cached on Windows.
- Pack with `bash /src/tools/linux/build-flatpak.sh /src/artifacts/k7-linux VERSION /tmp/K7-VERSION-linux-x64.flatpak`. The script stages the tree on the container filesystem. Do not point `flatpak-builder` at the Windows mount yourself.
- Do not weaken the script checks. A missing or tiny `K7.Clients.Shared.UI.styles.css` is the overlapping nav (Release fingerprints the scoped bundle, `index.html` still requests `styles.css`).
- `docker cp` the bundle to `C:\Users\Kaybi\Documents\K7-VERSION-linux-x64.flatpak`, then remove the container.
- Install line for the user: `flatpak install --user --reinstall` then `flatpak run com.k7.maui`. An icon or `k7://` handler that appears only after the next login is the desktop export, not a bad bundle.

Details: [docs/dev/releasing.md](docs/dev/releasing.md#linux-flatpak).

## References

- `docs/README.md` - Documentation index
- `.github/copilot-instructions.md` - Copilot entry point
- `.github/instructions/*.instructions.md` - Path-scoped pointers to `docs/dev` (Copilot `applyTo`)
- `docs/dev/design.md` - UI design constraints
- `CONTRIBUTING.md` - Setup and contributing
