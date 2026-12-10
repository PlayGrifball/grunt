using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.AspNetCore.Routing;
using Microsoft.OpenApi;
using Surprenant.Grunt.Gateway.Host.Auth;
using Surprenant.Grunt.Models;

namespace Surprenant.Grunt.Gateway.Host;

/// <summary>
/// The consumer API's OpenAPI document: served at /swagger/v1/swagger.json, and written at build time into the
/// TypeScript package (.github/scripts/generate-gateway-openapi.ps1).
/// </summary>
public static class GatewayOpenApi
{
    public const string DocumentName = "v1";

    /// <summary>
    /// The server the document names, for the published contract (the generated TypeScript client's default base URL).
    /// Unset, the document names none, so Swagger UI calls whichever host serves it.
    /// </summary>
    public const string ServerUrlKey = "OpenApi:ServerUrl";

    // Where the generator's description of a type differs from what the wire carries, or from what the published
    // TypeScript client has had.
    private static async Task DescribeTheWireAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context,
        CancellationToken cancellationToken)
    {
        var type = context.JsonTypeInfo.Type;
        var underlying = Nullable.GetUnderlyingType(type);
        var value = underlying ?? type;
        JsonSchemaType OrNull(JsonSchemaType schemaType) => underlying is null ? schemaType : schemaType | JsonSchemaType.Null;

        // Closed objects, as the published document has always had them (an empty one is `never` in the TypeScript client)
        if (context.JsonTypeInfo.Kind == JsonTypeInfoKind.Object && value != typeof(FileContentResult) && value != typeof(ProblemDetails))
            schema.AdditionalPropertiesAllowed = false;

        if (value == typeof(TimeSpan))
        {
            // Written by a converter (XML durations), which the generator describes as anything
            schema.Type = OrNull(JsonSchemaType.String);
            schema.Format = "date-span";
        }
        else if (value == typeof(int) && schema.Type is null)
        {
            // An int read by a lenient converter, and written as a number
            schema.Type = OrNull(JsonSchemaType.Integer);
        }
        else if (value.IsEnum && schema.Enum is { } names)
        {
            // Enums are names on the wire. The generator gives them no type, and a nullable use of one that is seen first
            // puts null among the names of the shared schema and leaves out its description.
            schema.Type = JsonSchemaType.String;
            schema.Enum = names.Where(name => name is not null && !name.IsJsonNullSentinel()).ToList();
            if (underlying is not null)
                schema.Description ??= (await context.GetOrCreateSchemaAsync(underlying, cancellationToken: cancellationToken)).Description;
        }
        else if (value == typeof(FileContentResult))
        {
            // Raw bytes: described where they are used, not as a named type of the client
            schema.Metadata?.Remove("x-schema-id");
        }
        else if (value == typeof(ProblemDetails))
        {
            // Its extension members
            schema.AdditionalProperties = new OpenApiSchema();
        }
        else if (value.IsGenericType && value.GetGenericTypeDefinition() == typeof(HaloApiResultContainer<,>))
        {
            // Marked required because it is a constructor parameter; the client's types have never required it
            schema.Required = null;
        }
    }

    // The generator writes a nullable reference as oneOf [null, reference], and Swagger UI makes its example from the
    // first: every nested object would show as null. The order means nothing else, so put the type first.
    private static void PutNullLast(IOpenApiSchema? schema)
    {
        // A reference is not walked: its target is one of the components
        if (schema is not OpenApiSchema inline)
            return;
        if (inline.OneOf is [OpenApiSchema { Type: JsonSchemaType.Null } nothing, var something])
            inline.OneOf = [something, nothing];
        PutNullLast(inline.Items);
        PutNullLast(inline.AdditionalProperties);
        foreach (var property in inline.Properties?.Values ?? [])
            PutNullLast(property);
        foreach (var branch in inline.OneOf ?? [])
            PutNullLast(branch);
    }

    // The generator writes a <see cref> to a property as its declaration ("int HaloApiErrorContainer.Code"): leave the
    // property's name.
    private static void NameReferencedProperties(string schemaName, IOpenApiSchema schema)
    {
        var type = schemaName[(schemaName.LastIndexOf('.') + 1)..];
        var declaration = $@"[\w?\[\]]+ {Regex.Escape(type)}\.(\w+)";
        foreach (var property in schema.Properties?.Values.OfType<OpenApiSchema>() ?? [])
            if (property.Description is { } description)
                property.Description = Regex.Replace(description, declaration, "$1", RegexOptions.None, TimeSpan.FromSeconds(1));
    }

    /// <summary>The document at the paths and methods Swashbuckle answered, which readers of the hosted gateway may use.</summary>
    public static void MapGatewayOpenApi(this IEndpointRouteBuilder endpoints)
    {
        // The generator writes YAML for a route ending in .yaml or .yml, and maps GET only
        foreach (var extension in new[] { "json", "yaml", "yml" })
            endpoints.MapOpenApi($"/swagger/{{documentName}}/swagger.{extension}")
                .WithMetadata(new HttpMethodMetadata([HttpMethods.Get, HttpMethods.Head]));
    }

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
            options.AddSchemaTransformer(DescribeTheWireAsync);
            // Stable source action names make generated clients expose StatsGetMatchHistory instead of names
            // synthesized from every route segment (for example getHaloV1StatsPlayersByPlayerMatches).
            options.AddOperationTransformer((operation, context, _) =>
            {
                operation.OperationId = context.Description.ActionDescriptor.RouteValues["action"];
                return Task.CompletedTask;
            });
            options.AddDocumentTransformer((document, _, _) =>
            {
                foreach (var (name, schema) in document.Components?.Schemas ?? new Dictionary<string, IOpenApiSchema>())
                {
                    PutNullLast(schema);
                    NameReferencedProperties(name, schema);
                }

                return Task.CompletedTask;
            });
            options.AddDocumentTransformer((document, context, _) =>
            {
                // Without this the title is the assembly's name and the document's.
                document.Info = new OpenApiInfo { Title = "Grunt Gateway", Version = "1.0" };

                var serverUrl = context.ApplicationServices.GetRequiredService<IConfiguration>()[ServerUrlKey];
                // Not the generator's own (the request's scheme and host), which behind a proxy the gateway doesn't trust
                // would send Swagger UI's calls to plain http
                document.Servers = string.IsNullOrWhiteSpace(serverUrl) ? [] : [new OpenApiServer { Url = serverUrl }];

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
