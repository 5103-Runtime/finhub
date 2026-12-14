namespace FinHub.Api.Tests;

internal static class HttpResponseMessageExtensions
{
    /// <summary>
    /// The value of a response header, or null when the response does not carry it.
    /// </summary>
    public static string? Header(this HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out IEnumerable<string>? values) ? values.Single() : null;
}
