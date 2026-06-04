using System.Net.Http.Headers;

namespace Bff.Plans;

/// <summary>
/// Attaches a freshly minted Internal JWT as the <c>Bearer</c> credential on every outbound
/// request to Plans (#168). A per-request <see cref="DelegatingHandler"/> is used rather than
/// mutating <c>HttpClient.DefaultRequestHeaders</c>: the named client is reused across
/// concurrent requests, and each call gets its own short-lived token, set on the request
/// message in isolation.
/// </summary>
public sealed class InternalJwtHandler(InternalJwtGenerator jwtGenerator) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwtGenerator.Generate());
        return base.SendAsync(request, cancellationToken);
    }
}
