# Error handling

Every error is RFC 7807 ProblemDetails with two extensions:

```json
{ "status": 403, "title": "Forbidden", "detail": "Project limit reached. Please upgrade your plan.",
  "code": "PROJECT_LIMIT_REACHED", "details": null }
```

`code` is the contract with clients (convention `DOMAIN_ERROR`); `detail` is readable text.
Cross-cutting codes are in `src/Boilerplate.BuildingBlocks/Errors/ErrorCodes.cs`. `details` may be
null and only carries data safe to show a client. Invalid input is `422 GENERAL_VALIDATION_ERROR`.

## Raising an error
Throw `ApiException` or one of its helpers (`BadRequest`, `NotFound`, `Conflict`, `Forbidden`,
`Unavailable`), and test the response:

```csharp
throw ApiException.NotFound("PROJECT_NOT_FOUND", "Project not found");
```

Answer 404, not 403, for another tenant's data, so ids cannot be probed. Anything unexpected is logged
and answered with `500 GENERAL_UNKNOWN`.
