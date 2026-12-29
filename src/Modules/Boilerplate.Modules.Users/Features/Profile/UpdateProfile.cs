using System.ComponentModel.DataAnnotations;
using Boilerplate.BuildingBlocks.Contracts;
using Boilerplate.Modules.Users.Data;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Boilerplate.Modules.Users.Features;

/// <summary>Only the fields sent are changed.</summary>
public sealed record UpdateProfileRequest
{
    [MaxLength(100)] public string? Name { get; init; }
    [MaxLength(20)] public string? Phone { get; init; }
    [MaxLength(100)] public string? Company { get; init; }
    [MaxLength(100)] public string? JobTitle { get; init; }
    [MaxLength(100)] public string? Country { get; init; }
    [MaxLength(50)] public string? Timezone { get; init; }
    [MaxLength(500)] public string? Bio { get; init; }
    [MaxLength(200)] public string? Website { get; init; }
    [MaxLength(100)] public string? TaxId { get; init; }
    [MaxLength(255)] public string? AddressStreet { get; init; }
    [MaxLength(100)] public string? AddressCity { get; init; }
    [MaxLength(100)] public string? AddressState { get; init; }
    [MaxLength(20)] public string? AddressPostalCode { get; init; }
    [MaxLength(255)] public string? CompanyName { get; init; }
}

public static class UpdateProfile
{
    public static void MapUpdateProfile(this RouteGroupBuilder users) =>
        users.MapPatch("/me", HandleAsync).WithName("usersUpdateMe");

    private static async Task<Ok<UserResponse>> HandleAsync(
        UpdateProfileRequest request,
        UsersDbContext db,
        AccountContext account,
        IEnumerable<IBillingProfileSync> billing,
        ILoggerFactory loggers,
        CancellationToken cancellationToken)
    {
        var id = account.Require().Id;
        var user = await db.Users.SingleAsync(u => u.Id == id, cancellationToken);
        user.Name = request.Name ?? user.Name;
        user.Phone = request.Phone ?? user.Phone;
        user.Company = request.Company ?? user.Company;
        user.JobTitle = request.JobTitle ?? user.JobTitle;
        user.Country = request.Country ?? user.Country;
        user.Timezone = request.Timezone ?? user.Timezone;
        user.Bio = request.Bio ?? user.Bio;
        user.Website = request.Website ?? user.Website;
        user.TaxId = request.TaxId ?? user.TaxId;
        user.AddressStreet = request.AddressStreet ?? user.AddressStreet;
        user.AddressCity = request.AddressCity ?? user.AddressCity;
        user.AddressState = request.AddressState ?? user.AddressState;
        user.AddressPostalCode = request.AddressPostalCode ?? user.AddressPostalCode;
        user.CompanyName = request.CompanyName ?? user.CompanyName;
        await db.SaveChangesAsync(cancellationToken);

        if (request is not
            {
                TaxId: null, AddressStreet: null, AddressCity: null, AddressState: null,
                AddressPostalCode: null, Country: null, CompanyName: null,
            })
        {
            var profile = new BillingProfile(user.Id, user.Email, user.CompanyName ?? user.Name, user.TaxId,
                user.AddressStreet, user.AddressCity, user.AddressState, user.AddressPostalCode, user.Country);
            foreach (var sync in billing)
            {
                try
                {
                    await sync.SyncAsync(profile, cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // The profile is saved; a billing provider outage must not fail the request.
                    loggers.CreateLogger("Users").LogWarning(exception, "Billing profile sync failed");
                }
            }
        }

        return TypedResults.Ok(UserResponse.From(user));
    }
}
