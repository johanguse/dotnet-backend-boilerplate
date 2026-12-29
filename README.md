# .NET API boilerplate

.NET 11 Minimal APIs, EF Core 11, PostgreSQL and Keycloak.

## Quick start
Needs Docker and the .NET 11 SDK.

```bash
make up
```

| Service | URL |
|---|---|
| API docs (Scalar, Development & Staging) | http://localhost:5080/docs |
| Health | http://localhost:5080/health |
| Keycloak (admin / admin) | http://localhost:8081 |
| PostgreSQL | localhost:5433 |

Try the API with `http/api.http`. For hot-reload inside Docker run `make dev` (uses the `dev` stage
in `Dockerfile` via `compose.dev.yaml`), or run on the host with `make infra migrate seed run`.
For staging, `compose.staging.yaml` deploys the exact same immutable `final` image with
`ASPNETCORE_ENVIRONMENT=Staging`, `appsettings.Staging.json`, and `--migrate --seed` (`make staging`).

## Layout
A modular monolith with vertical slices.

```
src/Boilerplate.BuildingBlocks      auth, errors, tenancy contracts, storage, email, audit, rate limiting
src/Modules/Boilerplate.Modules.*
    Users                           profile, avatar, user administration
    Organizations                   tenants, members, invitations, projects
    Billing                         Stripe plans, checkout, plan changes, webhooks
    Fiscal                          Brazilian tax information and NFS-e (off by default)
src/Boilerplate.Api                 host: modules, pipeline, health, uploads, AI chat
keycloak/realm.json                 local realm, also used by the integration tests
```

Each module has `Features/`, `Domain/` and `Data/`, its own database schema and audit table. In
`Features/`, each operation has its own file with its request, route and handler, grouped in folders
such as `Projects/` or `Subscriptions/`; the module class registers the routes. Modules
never reference each other; they talk through `BuildingBlocks/Contracts`. A new module implements
`IModule` and is added to the `modules` array in `Program.cs`.

## Multitenancy
An organization is a tenant. All tenants share one database, separated by `organization_id`.

- Roles are `owner`, `admin`, `member` and `viewer`, stored in the database, not in Keycloak.
- `OrganizationsDbContext` has query filters, so organizations and projects of other tenants are
  invisible by default. `IgnoreQueryFilters` is for system code such as webhooks.
- For writes, also check the role: `db.RequireAsync(organizationId, account, OrgRole.Member, ct)`.
- A new tenant table needs an `OrganizationId`, a query filter and a test showing another tenant
  cannot reach it.
- `system:admin` does not open other tenants' organizations or projects. It does open any file.

## Endpoints
Under `/api/v1`: `users`, `organizations`, `invitations`, `projects`, `subscriptions`, `uploads`,
`chat`, `fiscal`, `webhooks/stripe`, `me` and `health`. The full list is in the API docs.
Login and registration belong to Keycloak; the local user profile is created on the first request.

## Auth
- `boilerplate-api` owns the client roles; `boilerplate-web` is the public PKCE client.
- Roles are read from `resource_access["boilerplate-api"].roles`. Realm roles are ignored.
- `system:admin` is required for `/users/admin/*`.
- Deleting a user keeps a disabled row, so the same login cannot reappear. Remove the Keycloak
  account as well.

The realm file is for local development: it has weak passwords and the password grant enabled.
Do not import it into a shared Keycloak. The import is skipped if the realm already exists.

## Configuration
Environment variables. Locally, `appsettings.Development.json` supplies the first two groups; copy `.env.example` to `.env` for optional Docker Compose overrides.

| Feature | Variables |
|---|---|
| Core | `ConnectionStrings__Database`, `Keycloak__Authority`, `Keycloak__ClientId`, `Cors__Origins__0` |
| Reverse proxy | `ForwardedHeaders__KnownProxies__0`, `ForwardedHeaders__KnownIPNetworks__0`, `ForwardedHeaders__ForwardLimit` |
| Links and redirects | `Frontend__Url` |
| Stripe | `Stripe__SecretKey`, `Stripe__WebhookSecret`, `Stripe__Prices__pro__Monthly` (also `Yearly`, `business`) |
| Files (Cloudflare R2) | `Storage__Endpoint`, `Storage__AccessKeyId`, `Storage__SecretAccessKey`, `Storage__Bucket`, `Storage__PublicUrl` |
| Email (Cloudflare) | `Email__AccountId`, `Email__ApiToken`, `Email__From` |
| AI chat (OpenRouter) | `Chat__ApiKey`, `Chat__Model`, `Chat__MaxTokens` |
| Fiscal | `Fiscal__Enabled`, `Fiscal__IssueOnPayment`, `Fiscal__Production`, `Fiscal__ApiKey`, `Fiscal__WebhookSecret`, `Fiscal__Company__Cnpj` and the other `Company` fields |
| Telemetry | `OTEL_EXPORTER_OTLP_ENDPOINT` |

An unconfigured integration answers 503. Without email settings, Development logs the message and
other environments fail the invitation.

With `make up`, Compose passes `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET`, `R2_ENDPOINT_URL`,
`R2_ACCESS_KEY_ID`, `R2_SECRET_ACCESS_KEY`, `OPENROUTER_API_KEY` and `FISCAL_ENABLED` through.

Migrations never run at startup; run `--migrate` as a release step. It also creates the plans and
applies the configured Stripe price ids, so run it again after changing them. Pass `--seed`
(or `make seed`) in `Development` or `Staging` to idempotently seed demo users (matching
`keycloak/realm.json`), a sample organization, memberships, and projects; `--seed` refuses to run in
`Production`.

Point the Stripe webhook at `/api/v1/webhooks/stripe` with these events:
`checkout.session.completed`, `customer.subscription.*`, `invoice.paid`, `invoice.payment_failed`,
`charge.refunded`, `charge.dispute.created`.

### NFS-e
`Fiscal__IssueOnPayment=true` issues a real tax document for each paid invoice, to whoever started
checkout. Test against the sandbox first (`Fiscal__Production` unset). A record with status `error`
or a lasting `processing` is not retried automatically; check it with Fiscal Nacional first.

Coverage below 80% fails `dotnet test`. Errors: see `docs/error-handling.md`.

## Requests
- Every response has `X-Correlation-ID`; a safe incoming value is reused and appears in logs.
- Rate limit: `RateLimit__PermitPerMinute` (default 100) per user, or per IP when anonymous. It is
  in memory, so each replica counts separately. Behind a reverse proxy, set
  `ForwardedHeaders__KnownProxies__0` or `ForwardedHeaders__KnownIPNetworks__0` to your proxy's
  address/CIDR, otherwise anonymous callers share one limit.

## Production: Keycloak on its own subdomain
Use separate hosts, for example `auth.example.com` for Keycloak and `api.example.com` for the API.

| Keycloak setting | Value |
|---|---|
| command | `start` (not `start-dev`), with an external PostgreSQL |
| `KC_HOSTNAME` | `https://auth.example.com` |
| `KC_HTTP_ENABLED` | `true`, only if a proxy terminates TLS |
| `KC_PROXY_HEADERS` | `xforwarded`, only behind a proxy that overwrites those headers |

| API setting | Value |
|---|---|
| `Keycloak__Authority` | `https://auth.example.com/realms/<realm>` |
| `Keycloak__ClientId` | `boilerplate-api` |
| `Cors__Origins__0` | your front-end origin |

Restrict `/admin` and the `master` realm at the proxy. Create the production realm without the sample
users, without the password grant and with your own redirect URIs. Changing the hostname later changes
the token issuer and signs everyone out, so choose it early.

## Starting a project from this
Run `make rename name=Acme` (optionally `slug=acme`) to rename `Boilerplate` across projects,
namespaces, Docker, CI, and Keycloak config, and drop the modules you do not need. New tenant
features copy `src/Modules/Boilerplate.Modules.Organizations/Features/Projects/CreateProject.cs`.
Coding rules for people and AI agents, including the C# 15 and .NET 11 features to use, are in
`AGENTS.md`.

## License
[MIT](LICENSE)
