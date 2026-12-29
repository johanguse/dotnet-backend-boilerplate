# Project
- .NET 11, Minimal APIs, EF Core 11, PostgreSQL
- Build: dotnet build -warnaserror
- Test: dotnet test (must pass before "done")

# Code
- Primary constructors, records for DTOs
- Async all the way, pass CancellationToken

# API
- TypedResults, errors as ProblemDetails
- New endpoints: copy src/Modules/Boilerplate.Modules.Organizations/Features/Projects/CreateProject.cs

# Data
- AsNoTracking for reads
- Select projections, never return entities
- Tenant data has an OrganizationId, a query filter, a role check on writes and an isolation test

# Never
- Touch .env or production config
- Add a NuGet package without asking

# Packages
Do not use packages that moved to commercial licensing (from that version on):
AutoMapper 15, MediatR 13, FluentAssertions 8, MassTransit 9, EPPlus 5, EFCore.BulkExtensions,
Duende IdentityServer, NServiceBus 2.5, ServiceStack 4, SixLabors.ImageSharp 3,
SixLabors.ImageSharp.Web 3, SixLabors.ImageSharp.Drawing 2, SixLabors.Fonts 2, QuestPDF,
DocX 1.5, Extended WPF Toolkit 3.7, iTextSharp 5.

Use instead:
- Swashbuckle: built-in OpenAPI + Scalar
- Newtonsoft: the built-in JSON serializer
- FluentValidation (simple rules): AddValidation
- AutoMapper: manual or Mapperly
- MediatR: plain handlers
- FluentAssertions: AwesomeAssertions

# C# 15 and .NET 11
Use these in new and touched code where they fit. Do not rewrite working code just to use them.
- Fixed set of subtypes: `closed` base record and a switch expression without `_`
- One value of several unrelated types: `union`. Over HTTP it binds from the body only,
  and two object cases need a JSON type classifier
- `[with(capacity: n), ..]` to pass constructor arguments in a collection expression
- Labeled `break`/`continue` instead of flag variables or `goto`
- Extension blocks (including indexers) for new extension members
- LINQ `FullJoin`, and the tuple-returning `Join`/`GroupJoin` for in-memory data
- Runtime async is on for every project (Directory.Build.props)

# ASP.NET Core 11 and EF Core 11
- Cross-field or database-backed validation: `IAsyncValidatableObject` / `AsyncValidationAttribute`
- Server-sent events: `TypedResults.ServerSentEvents`
- OpenAPI is 3.2 by default; transformers use Microsoft.OpenApi 3.x
- `MaxByAsync`/`MinByAsync` instead of ordering and taking the first
- Complex types for value objects; do not combine TPC with a JSON column (broken in EF 11.0.0)
- `dotnet ef database update <Name> --add` only for a module's first migration
- `[ShortCircuit]` skips all later middleware (auth, CORS, rate limits, security headers)

# Strings
- Compare with an explicit `StringComparison`; never `ToLower()` just to compare
- `InvariantCulture` for anything a machine reads
- Slice with `AsSpan`/`AsMemory` when the API accepts it
- `[GeneratedRegex]`, never `new Regex` per call; `SearchValues` in a static field for repeated searches
- `StringStream` to stream a large string instead of encoding it to a byte array

# Vertical slices
- One command or query per file in the module's `Features/`, with its request, response, route and handler
- Handlers use the module's DbContext directly: no repository or service layer
- Rules shared by several slices go on the domain entity
- A slice does not call another slice; deleting it breaks only its route registration
- Each slice has an integration test over HTTP that checks the response and the stored state
