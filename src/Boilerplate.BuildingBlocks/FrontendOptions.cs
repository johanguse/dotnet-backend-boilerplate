namespace Boilerplate.BuildingBlocks;

public sealed class FrontendOptions
{
    public const string Section = "Frontend";

    public string Url { get; init; } = "http://localhost:3000";

    public string Link(string path) => Url.TrimEnd('/') + path;

    /// <summary>Redirect targets given by clients must stay on the frontend.</summary>
    public bool Owns(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var target)
        && Uri.TryCreate(Url, UriKind.Absolute, out var own)
        && target.Scheme == own.Scheme && target.Authority == own.Authority && target.UserInfo.Length == 0;
}
