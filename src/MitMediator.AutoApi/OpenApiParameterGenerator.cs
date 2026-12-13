using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.OpenApi;
using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi;

internal static class OpenApiParameterGenerator
{
    public static IList<OpenApiParameter> GenerateFromType(Type type, string prefix = "")
    {
        var parameters = new List<OpenApiParameter>();
        GenerateRecursive(type, prefix, parameters, [], new NullabilityInfoContext());
        return parameters;
    }

    public static void RemoveKeyPropertiesFromRequestBody(
        OpenApiOperation operation,
        Type requestType,
        JsonSerializerOptions serializerOptions,
        OpenApiDocument? document = null)
    {
        if (operation.RequestBody?.Content is null)
        {
            return;
        }

        var keyProperties = KeyRequestProperties.GetNames(requestType);
        var jsonNames = serializerOptions.GetTypeInfo(requestType).Properties
            .Where(property => property.AttributeProvider is PropertyInfo member && keyProperties.Contains(member.Name))
            .Select(property => property.Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var (contentType, mediaType) in operation.RequestBody.Content)
        {
            if (mediaType.Schema is not { } schema) continue;
            var names = contentType == "application/json" ? jsonNames : jsonNames.Union(keyProperties).ToHashSet();
            // Multipart forms combine the file and DTO schemas using allOf.
            if (schema is OpenApiSchema { AllOf.Count: > 0 } form)
            {
                var copy = (OpenApiSchema)form.CreateShallowCopy();
                copy.AllOf = form.AllOf.Select(part => WithoutKeys(part, names, document)).ToList();
                mediaType.Schema = copy;
            }
            else
            {
                mediaType.Schema = WithoutKeys(schema, names, document);
            }
        }
    }

    private static IOpenApiSchema WithoutKeys(IOpenApiSchema schema, HashSet<string> names, OpenApiDocument? document)
    {
        IOpenApiSchema? resolved = schema;
        if (schema is OpenApiSchemaReference reference)
        {
            // ASP.NET may leave the reference unbound until after operation transformers run.
            resolved = reference.Target;
            if (resolved is null && reference.Reference.Id is { } id && document?.Components?.Schemas is { } schemas)
                schemas.TryGetValue(id, out resolved);
        }

        if (resolved is not OpenApiSchema { Properties: { } properties } source || !names.Any(properties.ContainsKey))
            return schema;

        // Keep the component intact for responses and other uses of the DTO.
        var body = (OpenApiSchema)source.CreateShallowCopy();
        body.Properties = new Dictionary<string, IOpenApiSchema>(properties);
        body.Required = source.Required?.ToHashSet();
        foreach (var name in names)
        {
            body.Properties.Remove(name);
            body.Required?.Remove(name);
        }

        return body;
    }

    private static void GenerateRecursive(Type type, string prefix, IList<OpenApiParameter> parameters,
        HashSet<Type> path, NullabilityInfoContext nullability)
    {
        if (!path.Add(type)) return;
        var keyProperties = KeyRequestProperties.GetNames(type);
        foreach (var prop in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (keyProperties.Contains(prop.Name) || prop.GetIndexParameters().Length != 0)
            {
                continue;
            }

            var name = string.IsNullOrEmpty(prefix) ? prop.Name : $"{prefix}.{prop.Name}";
            var isNullable = nullability.Create(prop).ReadState == NullabilityState.Nullable;
            var propType = prop.PropertyType;
            var actualType = Nullable.GetUnderlyingType(propType) ?? propType;

            if (actualType.IsEnum)
            {
                parameters.Add(new OpenApiParameter
                {
                    Name = name,
                    In = ParameterLocation.Query,
                    Required = !isNullable,
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Enum = Enum.GetNames(actualType)
                            .Select(n => (JsonNode)JsonValue.Create(n)!)
                            .ToList()
                    }
                });
            }
            else if (actualType == typeof(string) || actualType.IsPrimitive || actualType == typeof(decimal) || actualType == typeof(DateTime) ||
                     actualType == typeof(DateTimeOffset) || actualType == typeof(Guid))
            {
                parameters.Add(new OpenApiParameter
                {
                    Name = name,
                    In = ParameterLocation.Query,
                    Required = !isNullable,
                    Schema = new OpenApiSchema
                    {
                        Type = MapToOpenApiType(actualType),
                        Format = MapToOpenApiFormat(actualType)
                    }
                });
            }
            else if (actualType.IsArray || (typeof(IEnumerable).IsAssignableFrom(actualType) && actualType.IsGenericType))
            {
                var itemType = actualType.IsArray ? actualType.GetElementType()! : actualType.GetGenericArguments()[0];
                var actualItemType = Nullable.GetUnderlyingType(itemType) ?? itemType;

                parameters.Add(new OpenApiParameter
                {
                    Name = name,
                    In = ParameterLocation.Query,
                    Required = !isNullable,
                    Schema = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Array,
                        Items = CreateItemSchema(actualItemType)
                    },
                    Style = ParameterStyle.Form,
                    Explode = true
                });

                if (IsComplexType(actualItemType))
                {
                    GenerateRecursive(actualItemType, $"{name}[]", parameters, path, nullability);
                }
            }
            else if (IsComplexType(actualType))
            {
                GenerateRecursive(actualType, name, parameters, path, nullability);
            }
        }
        path.Remove(type);
    }

    private static OpenApiSchema CreateItemSchema(Type type)
    {
        if (type.IsEnum)
        {
            return new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Enum = Enum.GetNames(type)
                    .Select(n => (JsonNode)JsonValue.Create(n)!)
                    .ToList()
            };
        }

        return new OpenApiSchema
        {
            Type = MapToOpenApiType(type),
            Format = MapToOpenApiFormat(type)
        };
    }

    private static bool IsComplexType(Type type)
    {
        return !type.IsPrimitive
               && type != typeof(string)
               && type != typeof(decimal)
               && type != typeof(DateTime)
               && type != typeof(DateTimeOffset)
               && type != typeof(Guid)
               && !type.IsEnum;
    }

    private static JsonSchemaType MapToOpenApiType(Type type)
    {
        return type switch
        {
            var t when t == typeof(string) => JsonSchemaType.String,
            var t when t == typeof(int) || t == typeof(long) || t == typeof(short) => JsonSchemaType.Integer,
            var t when t == typeof(float) || t == typeof(double) || t == typeof(decimal) => JsonSchemaType.Number,
            var t when t == typeof(bool) => JsonSchemaType.Boolean,
            _ => JsonSchemaType.String
        };
    }

    private static string? MapToOpenApiFormat(Type type)
    {
        return type switch
        {
            var t when t == typeof(int) => "int32",
            var t when t == typeof(long) => "int64",
            var t when t == typeof(float) => "float",
            var t when t == typeof(double) => "double",
            var t when t == typeof(decimal) => "decimal",
            var t when t == typeof(DateTime) || t == typeof(DateTimeOffset) => "date-time",
            var t when t == typeof(Guid) => "uuid",
            _ => null
        };
    }
}