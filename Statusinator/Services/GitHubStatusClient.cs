using System.Net.Http;
using System.Text.Json;

namespace Statusinator.Services;

public sealed class GitHubStatusClient(HttpClient httpClient)
{
    private static readonly Uri SummaryUri =
        new("https://www.githubstatus.com/api/v2/summary.json");

    public async Task<IReadOnlyDictionary<string, string>> GetComponentsAsync(
        CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(SummaryUri, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("components", out var components) ||
            components.ValueKind != JsonValueKind.Array)
        {
            throw new JsonException("The response did not contain a components array.");
        }

        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var component in components.EnumerateArray())
        {
            if (component.ValueKind == JsonValueKind.Object &&
                component.TryGetProperty("name", out var nameElement) &&
                component.TryGetProperty("status", out var statusElement) &&
                nameElement.ValueKind == JsonValueKind.String &&
                statusElement.ValueKind == JsonValueKind.String)
            {
                var name = nameElement.GetString();
                var status = statusElement.GetString();
                if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(status))
                {
                    result[name] = status;
                }
            }
        }

        return result;
    }
}
