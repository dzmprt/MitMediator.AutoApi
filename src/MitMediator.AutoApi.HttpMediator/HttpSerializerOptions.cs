using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using MitMediator.AutoApi.Abstractions;

namespace MitMediator.AutoApi.HttpMediator;

internal static class HttpSerializerOptions
{
    internal static readonly JsonSerializerOptions Request = CreateRequestSerializerOptions();
    internal static readonly JsonSerializerOptions Response = CreateResponseSerializerOptions();

    private static JsonSerializerOptions CreateResponseSerializerOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            TypeInfoResolver = new PrivateSetterResolver()
        };
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }

    private static JsonSerializerOptions CreateRequestSerializerOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(typeInfo =>
        {
            if (typeInfo.Kind != JsonTypeInfoKind.Object)
            {
                return;
            }

            var keyPropertyNames = KeyRequestProperties.GetNames(typeInfo.Type);

            foreach (var property in typeInfo.Properties)
            {
                if (property.AttributeProvider is PropertyInfo propertyInfo &&
                    keyPropertyNames.Contains(propertyInfo.Name))
                {
                    property.ShouldSerialize = static (_, _) => false;
                }
            }
        });

        return new JsonSerializerOptions
        {
            TypeInfoResolver = resolver
        };
    }
}
