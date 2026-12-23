# CampusHostels launch review and improvement plan

This review covers the repository layout, ASP.NET API, Django admin backend, customer and manager React apps, image server, Docker/nginx, and the existing security notes. It is a source review, not a production penetration test or an accessibility audit. Findings should be confirmed against the exact release commit and deployment environment.

## Summary

The project already has useful foundations: API application services and EF repositories, JWT startup checks, DTOs and validators, separate customer and manager apps, containerized services, and a substantial security findings document. The main architectural inconsistency is that many API controllers still own database queries and business rules directly. Your instinct is sound: controllers should primarily handle HTTP concerns, application services should coordinate use cases and authorization/business rules, and repositories (or focused query services) should own persistence details.

Repositories are not an end in themselves. EF Core already provides a unit-of-work and query abstraction, and adding a generic repository over every `DbSet` can make queries harder to understand. Prefer a small, feature-focused repository/query contract where it hides persistence details or gives a stable test seam. Keep multi-step business workflows in application services. Use DTO projections and `AsNoTracking` for reads.

## Organization and architecture

### Observed

- The API has `API/Controllers`, `Application/Services`, `Application/Interfaces`, `Infrastructure/Repositories`, `Infrastructure/Data`, and `Domain` folders. This is a workable layered start.
- Controllers no longer directly inject `ApplicationDbContext`; payment and tenancy ownership checks use their application services, and managed-property metrics use a focused query service.
- Existing service/repository conventions are inconsistent. For example, `ReviewRatingService` takes both a repository and `ApplicationDbContext`, while some services use repositories more consistently.
- API namespaces repeat `API` (`CampusHostels.API.API.Controllers`), and related maintenance/payment/report endpoints are split across large controller files.
- The Django admin backend is a separate app with a small model/view surface. The JavaScript customer frontend and TypeScript admin frontend use different conventions and API handling patterns.
- The repository has multiple overlapping top-level and feature-specific documents (including `README.md`, `PROJECT_SUMMARY.md`, `QUICK_REFERENCE.md`, `SETUP_INSTRUCTIONS.md`, `VULNERABILITIES.md`, and `docs/*`), so it is not obvious which is authoritative.

### Recommended target

Use a consistent request path:

`Controller (HTTP, status codes, claims) → Application service (use case, rules) → feature repository/query contract → EF Core`

For read-heavy reporting, a focused query service is also reasonable; do not force a repository abstraction if it only forwards a single EF call without adding meaning. Avoid returning EF entities from API actions. Keep controller inputs/outputs as DTOs and make cancellation tokens flow through every async layer.

### Refactor order

1. **Done:** Move dashboard and report query construction into `IDashboardService` and `IReportsService`, keeping manager claim parsing and HTTP response mapping in controllers while enforcing query scope in the service contract.
2. **Done:** Extract maintenance use cases into `IMaintenanceService`, including tenant ownership, manager scoping, and status transitions.
3. **Done:** Extract managed payment and tenant listing queries and remove direct context injection from payment, property, and tenancy controllers.
4. For each feature, use a focused repository/query interface with methods named for domain operations (for example, `GetScopedRequests`, `GetRecentActivity`, `SaveSubscription`). Avoid a single generic CRUD repository.
5. Standardize namespaces and feature organization after behavior is covered: either retain the current layered folders with feature subfolders, or migrate gradually to feature folders such as `Features/Maintenance/{Contracts,Service,Repository,Controller}`. Do not combine a broad folder move with behavioral changes.
6. Keep DI registration explicit or move registrations into clear extension methods (`AddApplication`, `AddInfrastructure`) once the boundaries are stable.

### Changes made so far

Push subscription persistence now uses `IManagerPushSubscriptionRepository` and `IManagerPushSubscriptionService`; `PushController` no longer injects `ApplicationDbContext`. Subscription validation and HTTP response decisions stay at the API boundary; persistence and the device limit are behind the service/repository boundary. This is a small example to repeat with the other endpoints.

Dashboard, report, maintenance, managed-payment, and tenant query/use-case logic now lives behind application service interfaces. Controllers retain claim parsing, HTTP authorization responses, and request validation; manager-scoped services receive an explicit `ManagerDataScope`. Focused service tests cover property ownership, maintenance state transitions, and tenant status summaries.

The admin app now declares `pnpm@10.8.1` as its package manager; its unused npm lockfile was removed to match the Docker build. A GitHub Actions CI workflow builds and tests the API and runs lint/build checks for both frontends. Integration tests use isolated in-memory SQLite, so they run locally without Docker or PostgreSQL. Payment and tenancy ownership queries are in application services; managed-property occupancy and revenue projections use a focused query service. Authorization and property-metric tests pass, along with all 61 infrastructure tests and the API integration test.

## Security and launch readiness

`VULNERABILITIES.md` already records many useful concrete findings and prior fixes. Treat it as a living checklist, verify each status against the release commit, and separate code fixes from production operations. The source review also surfaced these areas to confirm:

- **Secrets and history:** API and image server config are designed to read secrets from environment settings, and startup checks require a JWT key and database connection. Confirm every production secret that was ever committed has been rotated; deleting it from current files does not remove it from Git history. Check ignored local `.env` files are not included in build contexts or backups shared outside the team.
- **Authentication storage:** the customer app stores its bearer token in `localStorage` (`useAuthToken.js` and route/auth code). Any script injection can read it. Assess an HttpOnly, Secure, SameSite cookie and CSRF protection as a coordinated API/frontend change; at minimum harden against XSS and shorten token lifetime.
- **Payment integrity:** verify server-side price calculation, amount/currency matching, signed webhook validation, replay/idempotency handling, and that client-provided payment amounts cannot be trusted. Confirm webhook and callback behavior in production with the real provider configuration.
- **Abuse controls:** verify rate limits for login, password reset, payment initialization/verification, and public listing/search endpoints. Ensure lockout is timed and cannot be used for easy account denial of service.
- **Authorization:** audit every manager operation for property ownership scope, and every tenant operation for record ownership. Recheck exports, reports, maintenance, push subscriptions, and any admin/Django endpoints.
- **Uploads and image serving:** enforce file size, decoded content type, image dimensions, safe generated names, and storage quotas. Confirm the image server does not accept arbitrary paths or expose private uploads.
- **Transport and deployment:** confirm HTTPS-only public ingress, secure headers, restricted database/admin ports, non-root containers, pinned production image tags, least-privilege credentials, and a tested backup/restore path. Review nginx configuration and compose port bindings in the actual server environment.
- **Logs and personal data:** remove diagnostic logs that contain tokens, reset URLs, passwords, payment details, or unnecessary personal data. Define retention and access for logs and backups.
- **Dependency and build hygiene:** run dependency/secret scans in CI and ensure they gate release. The admin app now uses pnpm consistently in its lockfile, Docker build, and CI job.

Before launch, assign an owner and evidence for each unresolved high-severity item in `VULNERABILITIES.md`; do not infer a production fix solely from a code comment or previous branch note.

## UI and accessibility

- The customer app has several large page components (`RegisterPage.jsx`, `Payments.jsx`, `HostelDetails.jsx`, `LoginPage.jsx`, and `homepage.jsx`). Split data loading, form state, and reusable presentation into smaller components/hooks so loading, empty, error, and success states stay consistent.
- Standardize fetch behavior in both frontends. A shared client should handle auth headers, `response.ok`, non-JSON gateway errors, timeouts/abort, and a predictable error shape. Several service files parse JSON before checking status, which makes proxy errors harder to present cleanly.
- The customer app has no TypeScript or runtime prop validation. Incremental TypeScript migration or at least JSDoc schemas for API DTOs would reduce mismatches with the backend. Keep admin DTO types aligned with API responses.
- Review keyboard navigation, visible focus, form labels and error announcements, color contrast, responsive layouts, and screen-reader names for icon-only actions. The existing QA checklist is a useful starting point but should include these checks and real device/browser sizes.
- Make loading and empty states consistent for hostel search, unit availability, payments, maintenance, and admin tables. Preserve user input on recoverable failures and provide actionable retry guidance.
- Confirm images have useful alternative text, stable aspect ratios, responsive sizing, and an appropriate loading strategy. Verify broken image and slow-network behavior.
- Avoid using array indices as React keys for lists that can be inserted, removed, or reordered; use stable entity IDs.

## Reliability, data, and operations

- Make database migration failure stop deployment/startup visibly. Review startup migration and seeding paths so production does not silently run against an old schema.
- Review background jobs for bounded queries and batch processing; avoid loading all records and issuing per-record queries. Jobs should be idempotent, observable, and safe to retry.
- Add health/readiness checks that verify required dependencies without exposing configuration details. Define alerting for API errors, payment webhook failures, email delivery failures, job failures, and disk/database capacity.
- Document a production runbook: environment variables, migration procedure, smoke checks, rollback, backups/restore, and credential rotation. Identify one canonical setup document and link the other summaries to it.
- Review the Django admin database and API database responsibilities so there is one documented source of truth and no accidental split-brain writes.

## Engineering workflow

- Keep the new CI build/lint/test workflow green on a clean checkout; do not rely only on local pre-commit hooks. Ensure test project references and solution/workspace entry points work on a clean machine.
- Add focused tests as each controller is moved behind an application service, especially tenant/manager ownership, payment amount/currency checks, maintenance transitions, and pagination boundaries.
- Remove stale comments, dead code, temporary files/databases, and duplicate documentation after confirming they are not operational inputs. Keep generated artifacts and local state out of source control.
- Apply formatting and naming conventions consistently. Rename ambiguous types/files (`IReviewRating`, mixed `API` namespace, and files with trailing spaces) in isolated changes that preserve public API behavior.

## Suggested delivery sequence

1. Resolve launch-blocking security and deployment items from `VULNERABILITIES.md`, including production secret rotation and access/ownership checks.
2. Verify the new CI workflow on a clean checkout.
3. Standardize frontend API handling and close accessibility/responsive issues from the QA checklist.
5. Consolidate docs, add a deployment/runbook page, then perform staging smoke tests and a restore rehearsal.

## Limits

This review did not exercise the running application, inspect production infrastructure, validate live provider settings, or perform a formal security/accessibility test. Existing reports may describe another branch or date. Verify each finding on the commit and environment being released.
