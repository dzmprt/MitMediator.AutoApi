using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace MitMediator.AutoApi.HttpMediator;

internal sealed class PrivateSetterResolver : DefaultJsonTypeInfoResolver
{
    public override JsonTypeInfo GetTypeInfo(Type type, JsonSerializerOptions options)
    {
        var typeInfo = base.GetTypeInfo(type, options);

        foreach (var prop in typeInfo.Properties)
        {
            if (prop.Set is null && prop.AttributeProvider is PropertyInfo { SetMethod: not null } property)
                prop.Set = property.SetValue;
        }

        return typeInfo;
    }
}