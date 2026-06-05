namespace Bff.Plans;

/// <summary>
/// Relays a Plans response back to the frontend verbatim — same status, same body — across every BFF
/// edge endpoint that forwards a user operation to Plans (#176b/#177/#178). A success carries the
/// created/updated resource or is empty (e.g. 204 No Content); a domain failure carries a
/// ProblemDetails (422/409/404 with a <c>code</c>) the frontend maps to a UI message. An empty body
/// relays status only, so a 204 is not turned into an empty 200 with a content type. Factored here so
/// every forwarding endpoint relays the same way rather than re-implementing it (src/Bff/CLAUDE.md).
/// </summary>
internal static class PlansEdgeRelay
{
    public static async Task<IResult> RelayAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var body = await response.Content.ReadAsStringAsync(ct);
        if (string.IsNullOrEmpty(body))
            return Results.StatusCode((int)response.StatusCode);

        var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/json";
        return Results.Content(body, contentType, statusCode: (int)response.StatusCode);
    }
}
