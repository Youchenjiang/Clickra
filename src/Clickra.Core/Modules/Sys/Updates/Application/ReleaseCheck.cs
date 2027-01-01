namespace Clickra.Core.Modules.Sys.Updates.Application;

/// <summary>Finds out whether a newer version can be downloaded. Tests replace it, so that nothing goes online.</summary>
public interface IReleaseCheck
{
    /// <summary>The newer version, such as <c>4.9.0</c>; null when there is none or the answer could not be had.</summary>
    Task<string?> FindNewerAsync(string version);
}

/// <summary>
/// Asks GitHub for the address of the newest release, which ends in its version number. The request carries nothing
/// about the computer or its user, and nothing is downloaded. Being offline is normal and is not reported.
/// </summary>
/// <param name="createHandler">Makes the connection. Tests replace it.</param>
public sealed class ReleaseCheck(Func<HttpMessageHandler>? createHandler = null) : IReleaseCheck
{
    /// <summary>GitHub forwards this address to the newest release; people download from there.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SonarQube", "S1075", Justification = "The project's release page is fixed and documented.")]
    public const string LatestReleaseUrl = "https://github.com/Youchenjiang/Clickra/releases/latest";

    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(10);

    public async Task<string?> FindNewerAsync(string version)
    {
        try
        {
            // The forward is the answer, so it is read and not followed.
            using var client = new HttpClient(createHandler?.Invoke() ?? new HttpClientHandler { AllowAutoRedirect = false })
            {
                Timeout = LongestWait,
            };
            using var request = new HttpRequestMessage(HttpMethod.Head, LatestReleaseUrl);
            request.Headers.UserAgent.ParseAdd("Clickra");
            using HttpResponseMessage response = await client.SendAsync(request).ConfigureAwait(false);
            Version? latest = ReleaseVersion.Parse(response.Headers.Location?.OriginalString.Split('/')[^1]);
            return latest is not null && latest > ReleaseVersion.Parse(version) ? ReleaseVersion.Format(latest) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) // skipcq: CS-R1008
        {
            return null;
        }
    }
}
