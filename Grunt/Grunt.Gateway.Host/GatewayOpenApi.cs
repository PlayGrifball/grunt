using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using Surprenant.Grunt.Gateway.Host.Auth;

namespace Surprenant.Grunt.Gateway.Host;

/// <summary>
/// The consumer API's OpenAPI document: served at /swagger/v1/swagger.json, and written at build time into the
/// TypeScript package (.github/scripts/generate-gateway-openapi.ps1).
/// </summary>
public static class GatewayOpenApi
{
    public const string DocumentName = "v1";

    /// <summary>The path Swashbuckle served the document at, which readers of the hosted gateway already use.</summary>
    public const string DocumentRoute = "/swagger/{documentName}/swagger.json";

    /// <summary>
    /// The server the document names, for the published contract (the generated TypeScript client's default base URL).
    /// Unset, the served document names whichever host serves it, so Swagger UI calls that one.
    /// </summary>
    public const string ServerUrlKey = "OpenApi:ServerUrl";

    public static void AddGatewayOpenApi(this IServiceCollection services)
    {
        // The generator reads the HTTP JSON options, not MVC's: describe the schemas with the options the consumer API's
        // results are written with (HaloGatewayResults), so generated clients match the wire. Strict numbers, or the web
        // defaults describe every number as "integer or string".
        services.ConfigureHttpJsonOptions(options =>
        {
            var wire = HaloGatewayProtocol.JsonOptions;
            options.SerializerOptions.PropertyNamingPolicy = wire.PropertyNamingPolicy;
            options.SerializerOptions.NumberHandling = wire.NumberHandling;
            foreach (var converter in wire.Converters)
                options.SerializerOptions.Converters.Add(converter);
        });

        services.AddOpenApi(DocumentName, options =>
        {
            // This is the consumer API contract. Admin/browser/OAuth and health endpoints are operational surfaces,
            // not part of the generated Halo client API. OpenAPI drops route constraints, so the Guid match-id action has
            // the same method and path as the string one (and the same response): document the general action only.
            options.ShouldInclude = api =>
                api.RelativePath?.StartsWith("halo/v1/", StringComparison.OrdinalIgnoreCase) == true
                && api.ActionDescriptor.RouteValues["action"] != nameof(HaloInfiniteController.StatsGetMatchStatsByGuid);
            // Inline what the default inlines (primitives, arrays, dictionaries); name the rest as SchemaIds does.
            options.CreateSchemaReferenceId = type =>
                OpenApiOptions.CreateDefaultSchemaReferenceId(type) is null ? null : SchemaIds.For(type.Type);
            // Stable source action names make generated clients expose StatsGetMatchHistory instead of names
            // synthesized from every route segment (for example getHaloV1StatsPlayersByPlayerMatches).
            options.AddOperationTransformer((operation, context, _) =>
            {
                operation.OperationId = context.Description.ActionDescriptor.RouteValues["action"];
                return Task.CompletedTask;
            });
            options.AddDocumentTransformer((document, context, _) =>
            {
                // Without this the title is the assembly's name and the document's.
                document.Info = new OpenApiInfo { Title = "Grunt Gateway", Version = "1.0" };

                var serverUrl = context.ApplicationServices.GetRequiredService<IConfiguration>()[ServerUrlKey];
                if (!string.IsNullOrWhiteSpace(serverUrl))
                    document.Servers = [new OpenApiServer { Url = serverUrl }];

                document.Components ??= new OpenApiComponents();
                document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
                document.Components.SecuritySchemes[GatewayAuth.ConsumerScheme] = new OpenApiSecurityScheme
                {
                    In = ParameterLocation.Header,
                    Description = "A consumer API key configured in Gateway:ApiKeys.",
                    Name = HaloGatewayProtocol.DefaultApiKeyHeader,
                    Type = SecuritySchemeType.ApiKey,
                };
                document.Security =
                [
                    new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(GatewayAuth.ConsumerScheme, document)] = [],
                    },
                ];
                return Task.CompletedTask;
            });
        });
    }
}
