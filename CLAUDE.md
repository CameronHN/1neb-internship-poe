# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Commands

Run from the repo root unless noted. Target framework is .NET 10 (`net10.0`), so building needs the .NET 10 SDK.

- Restore/build the solution: `dotnet build Portfolio.sln` (currently 0 errors and 17 existing warnings: 16 nullable warnings in `Core/Entities` and one QuestPDF `Fonts` deprecation warning in `BaseResumePdfGenerator`)
- Run the API: `dotnet run --project Portfolio` (from `Portfolio/` also works). Swagger is served at `/swagger` in Development only.
- Apply migrations manually: `dotnet ef database update --project Infrastructure --startup-project Portfolio`
- Add a migration: `dotnet ef migrations add <Name> --project Infrastructure --startup-project Portfolio`
- API smoke testing: the Bruno collection lives in `Portfolio.WebApi/` (`.bru` files, one folder per controller).
- Bruno upkeep: when a route or a request DTO changes, update the matching `.bru` file in `Portfolio.WebApi/` in the same change.

Tests live in `Tests/Portfolio.Tests.csproj` (xUnit), which is part of `Portfolio.sln`. Run them with `dotnet test Portfolio.sln`. **Docker Desktop must be running**: the integration tests start a throwaway SQL Server 2022 container through Testcontainers (`Tests/Common/PortfolioApiFactory.cs`) and never touch `ProjectDb`. To run only the unit tests (no Docker needed), use `dotnet test Portfolio.sln --filter "FullyQualifiedName~UnitTests"`.

- `Tests/UnitTests/`: no database. Services are tested with NSubstitute mocks, plus `ExceptionHandlingMiddleware`.
- `Tests/IntegrationTests/`: every class is marked `[Collection(ApiCollection.Name)]` and shares one `PortfolioApiFactory` (the real `Program.cs` against the container, with `ValidateOnBuild`/`ValidateScopes` on). Covers repository ownership, DI, auth and the resume API.
- `Tests/Common/`: the factory, HTTP client helpers (use `https://localhost`, because the auth cookie is Secure), `TestHosts.WithSettings` (a separate host with extra configuration, and `X-Test-Client-IP` to choose the caller's IP) and PDF text/link extraction.

When you add a repository method that looks items up by id, add a matching test to `RepositoryOwnershipTests` that checks another user's id returns nothing.

Database: the connection string is `DefaultConnection` in `Portfolio/appsettings.json` (LocalDB `MSSQLLocalDb`, database `ProjectDb`). `ApplicationDbContext.OnConfiguring` has a fallback connection string, but `Program.cs` always configures the context, so the fallback is only used by design-time tools that don't pass the startup project.

## CI

- `.github/workflows/ci.yml` runs on every pull request and push to `main`: restore, the vulnerable-package check, a Release build and all tests (`ubuntu-latest` has Docker, so the integration tests run there too). The check is `.github/scripts/find-vulnerable-packages.sh`, which fails the build on any package, direct or transitive, with a known advisory of any severity.
- `.github/workflows/vulnerability-scan.yml` runs the same script on `main` every four hours, and on demand, and keeps one open issue labelled `security` up to date with the findings.
- `.github/dependabot.yml` opens monthly grouped minor and patch updates for NuGet and GitHub Actions. It holds back major updates of `Microsoft.*` packages, because they follow the .NET version.

## Branches

Name a branch `<type>/issue-<number>-<short-description>` when the work has a GitHub issue, and `<type>/<short-description>` when it doesn't, for example `feature/issue-32-customise-section-order`, `docs/issue-44-fix-stale-documentation` or `bugfix/bruno-auth-folder-order`.

- `<type>` is one of `feature` (new behaviour), `bugfix`, `improvement` (refactors, performance, dependency and framework upgrades), `security`, `docs` (including `CLAUDE.md`), `test` (test-only changes) or `ci` (workflows, Dependabot config).
- The description is a few lower-case words joined by hyphens that say what the branch changes.
- A branch does what its name says, all of it and nothing else: everything that purpose needs (code, tests, docs, `.bru` files) is done on that branch, and unrelated changes go on a branch of their own.
- Don't use a `claude/` prefix or a generated name such as `claude/sweet-ride-ukp3mf`. A Claude Code cloud session may start on a branch like that: create a branch named as above from `main` and push that one instead. This rule is standing permission to do so.
- Dependabot's own `dependabot/…` branches are exempt.

## Architecture

Layered, "onion" style, with dependencies pointing inward toward `Core`:

- `Core` (`Portfolio.Core`): entities, DTOs, exceptions, and the repository and service **interfaces** (`Contracts/`). No implementations.
- `Application` (`Portfolio.Application`): service implementations (`Services/`) and the QuestPDF document generators (`Documents/`). References `Core` only, never `Infrastructure`.
- `Infrastructure` (`Portfolio.Infrastructure`): `ApplicationDbContext` (ASP.NET Identity + EF Core SQL Server), repository implementations, the `Migrations/` folder, and `DbInitialiser`.
- `Portfolio` (`Portfolio.WebApi`): the startup project. Controllers, `Program.cs` (DI registration, Identity, CORS, middleware), and `ExceptionHandlingMiddleware`.

Things that are not obvious from any single file:

**Request flow.** Controller → service interface → service in `Application` → repository interface → repository in `Infrastructure`. Each layer registers its own types: repositories, `ApplicationDbContext` and `DbInitialiser` in `Infrastructure/DependencyInjection.cs` (`AddInfrastructure`), and services in `Application/DependencyInjection.cs` (`AddApplication`). `Program.cs` calls both. Everything is scoped. `IResumeGenerationService` is the exception: it is registered as a singleton because it is stateless.

**Users and auth.** `ApplicationUser` is an Identity user with a `Guid` key, and `IdentityRole<Guid>` is used for roles. Auth is cookie-based (not JWT): `ConfigureApplicationCookie` sets `Secure`, takes `SameSite` from `Auth:CookieSameSite` (`Lax` by default, `None` in `appsettings.Development.json` because the dev frontend is cross-site), and turns login/access-denied redirects into 401/403 responses for the API. The security stamp is checked on every request (`ValidationInterval = 0`), so logout (which rotates the stamp, ending every session for the user) and password changes take effect immediately. Logout requires a JSON body (`{}`) as CSRF protection. Controllers read the current user via the `ClaimsPrincipal.GetUserId()` extension and then scope every query by that id. Keep that pattern when adding endpoints; ownership checks are done in the repositories (e.g. `SavedResumeRepository.GetByIdAsync(id, userId)`), not in controllers.

**Login cookie keys.** `AddInfrastructure` keeps the ASP.NET Core data protection keys, which encrypt the login cookie, in the `DataProtectionKeys` table (`ApplicationDbContext` implements `IDataProtectionKeyContext`), so logins survive a restart or redeploy. Keep `SetApplicationName("Portfolio")` as it is: changing it logs everyone out. The keys are not encrypted in the table.

**Resume generation pipeline.** This is the core feature and spans several files:
1. `ResumeDataService` assembles a `ResumeDTO` by fetching the user's title, summary, skills, education, experience, certifications and links by the ids sent in a `ResumeRequest`.
2. `ResumeGenerationService` (`/api/Resume/create-pdf` is anonymous and takes a full `ResumeDTO` body; `/api/Resume/get-resume` is authorised and takes ids) turns that DTO into a PDF.
3. PDFs are QuestPDF documents. `BaseResumePdfGenerator` holds shared layout (page setup, header, social links) and draws the body: the header and Summary are fixed at the top, then the four movable sections (skills, experience, education, certifications) in the order from `ResumeDTO.SectionOrder`. `ResumePdfGenerator` (classic) and `SimplifiedResumePdfGenerator` supply a default order, one `Render…` method per section, and their own spacing/dividers (`BeforeSection`/`AfterSection`).

**Section order.** `ResumeRequest` (`get-resume`) and `ResumeDTO` have an optional `SectionOrder` (the `ResumeSection` enum and `ResumeSections` helper in `Core/Constants`: `skills`, `experience`, `education`, `certifications`). The DTOs, API and stored JSON keep the lower-case names as strings, so snapshots are read leniently; `ResumeSections.Resolve` is the single place that turns them into `ResumeSection` values and the final order: matches by name (not `Enum.TryParse`, which would accept numbers), ignores case and spaces, drops duplicates and unknown keys, then appends sections left out in the template's default order. The generators work with the enum only. Adding a section means a new enum member plus a case in `BaseResumePdfGenerator.HasData` and `RenderSection` (an unhandled member throws, so tests fail loudly) and a title in `ResumeSectionOrderPdfTests` (classic: experience, skills, education, certifications; simplified: skills, experience, education, certifications). Requests are validated strictly (`[ValidSectionOrder]` plus `[MaxLength(4)]`, so unknown keys such as `summary`, duplicates and over 4 entries are a 400); stored snapshots are read leniently because `Resolve` never throws. A section with no data is skipped. `get-resume` always draws the classic template. The anonymous `create-pdf` demo does not get the feature: `DemoResumeValidator` throws `ForbiddenException` (403) for any non-empty `SectionOrder`, but model binding rejects malformed values with a 400 first. Do not confuse this with `ItemListRequest.Order`, which sorts the items inside one section.

**Saved resumes and template types.** A saved resume stores the `ResumeDTO` as serialised JSON in `SavedResume.Data`, plus a `TemplateType` string. The allowed template names are the constants in `Application/Documents/TemplateTypes.cs` (`classic`, `simplified`). Adding a template means updating three places that must agree: the constants, the validation in `SavedResumeService.SaveResumeAsync`, and the `switch` in `SavedResumeService.GetBuilderForTemplate`. Because saved data is a JSON snapshot, changing the DTO shape affects how old saved resumes deserialise: new properties must be optional. `SectionOrder` is stored in that JSON (lower-cased by `SaveResumeAsync`, no migration), and a snapshot saved before it existed deserialises it as `null` and uses the template's default order. Keep the property name `SectionOrder` stable, because snapshots store it by that name.

**Rate limiting.** `Portfolio/RateLimiting/` registers the built-in .NET limiter; limits are in the `RateLimiting` section of `appsettings.json`. `[EnableRateLimiting("auth")]` (per IP) is on login/register/change-password and `[EnableRateLimiting("pdf")]` (per user) on authenticated PDF downloads. The anonymous `create-pdf` demo is marked `[DemoQuota]` (per-IP burst and daily quota) and every PDF action is marked `[PdfGeneration]` (one shared concurrency cap); both are enforced by the global limiter. A new PDF endpoint needs `[PdfGeneration]`. `PortfolioApiFactory` raises every limit, because all test clients share one in-memory IP; tests that check limits start their own host with `TestHosts.WithSettings`.

**Reverse proxies and CORS.** `UseTrustedProxies` (`Portfolio/ReverseProxy/`) must stay first in the pipeline, because the rate limits and HTTPS redirect use the IP and scheme it sets. It believes `X-Forwarded-For` and `X-Forwarded-Proto` only from the addresses in `ReverseProxy:TrustedProxies`, and does nothing while that list is empty (the default). Never call `UseForwardedHeaders` with both known lists empty: that trusts every sender, so any client could fake its IP. `AddFrontendCors` (`Portfolio/Cors/`) allows the origins in `Cors:AllowedOrigins`, which is empty except in `appsettings.Development.json`. The README's "Deployment Settings" section lists what to set when deploying.

**Request limits.** `ResumeDTO` has `[MaxLength]` caps (`ResumeLimits` in `Core/Constants`), `create-pdf` also checks the Demo page's item counts (`DemoResumeValidator`), and the PDF/save endpoints have `[RequestSizeLimit]`. A user can keep 50 saved resumes. Links in generated PDFs go through `SafeLink`, so only http(s) links are clickable.

**Seeding.** `DbInitialiser.InitialiseAsync` runs on every startup from `Program.cs` (before the app serves requests). It applies pending migrations and, only in Development or when `Database:SeedOnStartup` is true, seeds Bogus data into empty tables. The `Randomizer.Seed` is fixed so the data is deterministic. Note that `_context.Database.Migrate()` is not awaited; it is synchronous and runs before the seed.

**Errors.** Domain exceptions (`Core/Exceptions/CustomExceptions.cs`, e.g. `NotFoundException`, `TemplateTypeNotImplementedException`) are mapped to HTTP responses by `ExceptionHandlingMiddleware`: `ValidationException` is 400, `UnauthorizedAccessAppException` 401, `ForbiddenException` 403 (a well-formed request that uses a feature the caller does not have, e.g. section ordering on the anonymous demo), `NotFoundException` 404, `ConflictException` 409, `BusinessRuleViolationException` 422 and `TemplateTypeNotImplementedException` 501. Throw these from services rather than returning error codes from controllers.

**QuestPDF licence.** `Program.cs` sets `QuestPDF.Settings.License = LicenseType.Community` at startup. Keep that line if PDF generation is touched.

## Reference

- `README.md` has the setup steps, the database ERD, and the onion-architecture diagram (`POE_OArch_Diagram.png`). The ERD is a Mermaid diagram written by hand, so when you change an entity or add a migration, update it to match `Core/Entities` and `Infrastructure/Migrations/ApplicationDbContextModelSnapshot.cs`.
- The companion frontend is a Vite/React app on `http://localhost:5173`. In Development, CORS allows that origin and `http://localhost:3000`.
