# Project
- .NET 11, Minimal APIs, EF Core 11, PostgreSQL
- Build: dotnet build -warnaserror
- Test: dotnet test (must pass before "done")

# Code
- Primary constructors, records for DTOs
- Async all the way, pass CancellationToken

# API
- TypedResults, errors as ProblemDetails
- New endpoints: copy src/Modules/Boilerplate.Modules.Organizations/Features/CreateProject.cs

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
