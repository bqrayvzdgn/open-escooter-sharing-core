using System.Net.Http.Headers;

namespace EScooterSharing.FlowViewer;

/// <summary>
/// Forwards the page's <c>/api/...</c> calls to the monolith, so the browser stays on one origin and the API needs no
/// CORS rules for a development tool.
/// </summary>
internal static class ApiForwarder
{
    private static readonly string[] ForwardedHeaders = ["Authorization", "Idempotency-Key"];

    public static async Task<IResult> ForwardAsync(string path, HttpContext context, IHttpClientFactory clients)
    {
        var cancellationToken = context.RequestAborted;
        using var request = new HttpRequestMessage(new HttpMethod(context.Request.Method), path + context.Request.QueryString);
        if (context.Request.ContentType is { } contentType)
        {
            request.Content = new StreamContent(context.Request.Body);
            request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
        }

        foreach (var name in ForwardedHeaders)
        {
            if (context.Request.Headers.TryGetValue(name, out var value))
            {
                request.Headers.TryAddWithoutValidation(name, value.ToArray());
            }
        }

        try
        {
            using var response = await clients.CreateClient(nameof(ApiForwarder)).SendAsync(request, cancellationToken);
            context.Response.StatusCode = (int)response.StatusCode;
            context.Response.ContentType = response.Content.Headers.ContentType?.ToString();
            await response.Content.CopyToAsync(context.Response.Body, cancellationToken);
            return Results.Empty;
        }
        catch (HttpRequestException)
        {
            return Results.Problem("The API does not answer yet.", statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
