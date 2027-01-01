namespace Clickra.Core.Modules.Sys.Updates.Application;

/// <summary>Reads version numbers such as <c>4.7.0</c> or the release tag <c>v4.7.0.0</c>; the fourth number is always 0.</summary>
internal static class ReleaseVersion
{
    private const int UsedParts = 3;

    public static Version? Parse(string? text) =>
        Version.TryParse(text?.TrimStart('v'), out Version? version) && version.Build >= 0
            ? new Version(version.Major, version.Minor, version.Build)
            : null;

    public static string Format(Version version) => version.ToString(UsedParts);
}
