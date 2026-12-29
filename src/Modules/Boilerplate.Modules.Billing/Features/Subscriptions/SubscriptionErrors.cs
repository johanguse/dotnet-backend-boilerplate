using Boilerplate.BuildingBlocks.Errors;

namespace Boilerplate.Modules.Billing.Features;

internal static class SubscriptionErrors
{
    public static ApiException NotFound() =>
        ApiException.NotFound("SUBSCRIPTION_NOT_FOUND", "No subscription found");
}
