using System.Linq.Expressions;
using Boilerplate.BuildingBlocks.Api;
using Boilerplate.Modules.Users.Domain;

namespace Boilerplate.Modules.Users.Features;

public sealed record UserResponse(
    int Id, string Email, string? Name, string Role, string Status, bool IsActive, bool IsSuperuser,
    bool IsVerified, int MaxTeams, string? AvatarUrl, string? Phone, string? Company, string? JobTitle,
    string? Country, string? Timezone, string? Bio, string? Website, string? TaxId, string? AddressStreet,
    string? AddressCity, string? AddressState, string? AddressPostalCode, string? CompanyName,
    bool OnboardingCompleted, int OnboardingStep, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt) : ISnakeCase
{
    public static readonly Expression<Func<User, UserResponse>> Projection = u => new UserResponse(
        u.Id, u.Email, u.Name, u.Role, u.Status, u.IsActive, u.IsSuperuser, u.IsVerified, u.MaxTeams,
        u.AvatarUrl, u.Phone, u.Company, u.JobTitle, u.Country, u.Timezone, u.Bio, u.Website, u.TaxId,
        u.AddressStreet, u.AddressCity, u.AddressState, u.AddressPostalCode, u.CompanyName,
        u.OnboardingCompleted, u.OnboardingStep, u.CreatedAt, u.UpdatedAt);

    private static readonly Func<User, UserResponse> Compiled = Projection.Compile();

    public static UserResponse From(User user) => Compiled(user);
}
