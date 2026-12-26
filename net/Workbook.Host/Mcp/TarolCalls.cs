using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Http.Features;

namespace Workbook.Hosting.Mcp;

/// <summary>What an entry answered: its status, and its JSON (the answer, or the problem details with their code).</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The JSON, or <see langword="null"/> when it answered none.</param>
public sealed record TarolAnswer(int Status, JsonNode? Body)
{
    /// <summary>Whether the entry did what was asked.</summary>
    public bool Ok => Status is >= 200 and < 300;
}

/// <summary>
/// Runs one of the host's own HTTP entries within the current request, as its caller. The MCP tools have no way to the data but
/// this: roles, input checks, refusals and the change history are those of <c>/api</c>, and none of them is written twice (W-41).
/// The history says that a change came this way (W-47).
/// </summary>
/// <param name="endpoints">The host's endpoints.</param>
/// <param name="current">The current request: its caller and services.</param>
/// <param name="policies">Resolves the entries' policies.</param>
/// <param name="authorization">Evaluates them.</param>
public sealed class TarolCalls(EndpointDataSource endpoints, IHttpContextAccessor current, IAuthorizationPolicyProvider policies, IAuthorizationService authorization)
{
    /// <summary>Runs an entry.</summary>
    /// <param name="name">The entry: the model's name of the command, operation, view or list (<c>CreateChecklist</c>).</param>
    /// <param name="route">Its route values.</param>
    /// <param name="query">Its query; a <see langword="null"/> value is left out.</param>
    /// <param name="body">Its JSON body.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What it answered.</returns>
    /// <exception cref="InvalidOperationException">No entry has the name, or there is no current request.</exception>
    public async Task<TarolAnswer> Run(string name, IReadOnlyDictionary<string, string>? route = null, IReadOnlyDictionary<string, string?>? query = null,
        JsonObject? body = null, CancellationToken cancellationToken = default)
    {
        var caller = current.HttpContext ?? throw new InvalidOperationException("An entry runs within a request.");
        var endpoint = endpoints.Endpoints.OfType<RouteEndpoint>().SingleOrDefault(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName == name)
            ?? throw new InvalidOperationException($"The host has no entry named {name}.");

        // the authorization middleware ran for /mcp, not for this entry
        if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
        {
            var policy = await AuthorizationPolicy.CombineAsync(policies, endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>())
                ?? await policies.GetDefaultPolicyAsync();
            if (!(await authorization.AuthorizeAsync(caller.User, caller, policy)).Succeeded)
                return new TarolAnswer(StatusCodes.Status403Forbidden, null);
        }

        using var answer = new MemoryStream();
        using var input = new MemoryStream(body is null ? [] : Encoding.UTF8.GetBytes(body.ToJsonString()));
        var http = new DefaultHttpContext { RequestServices = caller.RequestServices, User = WorkbookHistory.ThroughAssistant(caller.User), RequestAborted = cancellationToken };
        http.TraceIdentifier = caller.TraceIdentifier;
        http.Request.Method = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods[0] ?? HttpMethods.Get;
        http.Request.Scheme = caller.Request.Scheme;
        http.Request.Host = caller.Request.Host;
        http.Request.Path = "/" + endpoint.RoutePattern.RawText?.TrimStart('/');
        foreach (var (key, value) in route ?? new Dictionary<string, string>())
            http.Request.RouteValues[key] = value;
        var asked = new QueryBuilder();
        foreach (var (key, value) in query ?? new Dictionary<string, string?>())
        {
            if (!string.IsNullOrEmpty(value))
                asked.Add(key, value);
        }
        http.Request.QueryString = asked.ToQueryString();
        if (body is not null)
        {
            http.Request.ContentType = "application/json";
            http.Request.ContentLength = input.Length;
            http.Request.Body = input;
            http.Features.Set<IHttpRequestBodyDetectionFeature>(HasBody.Instance);
        }
        http.Response.Body = answer;
        http.SetEndpoint(endpoint);
        await endpoint.RequestDelegate!(http);
        await http.Response.CompleteAsync();
        return new TarolAnswer(http.Response.StatusCode, answer.Length == 0 ? null : JsonNode.Parse(answer.ToArray()));
    }

    /// <summary>A number as a query's value.</summary>
    /// <param name="value">The number.</param>
    /// <returns>Its text.</returns>
    public static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private sealed class HasBody : IHttpRequestBodyDetectionFeature
    {
        public static readonly HasBody Instance = new();

        public bool CanHaveBody => true;
    }
}
