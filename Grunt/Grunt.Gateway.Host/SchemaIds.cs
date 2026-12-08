namespace Surprenant.Grunt.Gateway.Host;

/// <summary>
/// The names of the types in the OpenAPI document, which the TypeScript client's type names come from. A generic type's
/// <see cref="Type.FullName"/> carries each type argument's assembly, version included, so it would change with every
/// .NET release.
/// </summary>
public static class SchemaIds
{
    /// <summary>The full name; for a generic type, e.g. <c>Namespace.ContainerOfByteArrayAndError</c>.</summary>
    public static string For(Type type) => type.IsGenericType
        ? WithArguments(type.GetGenericTypeDefinition().FullName!, type)
        : type.FullName!;

    private static string Short(Type type)
    {
        if (type.IsArray) return Short(type.GetElementType()!) + "Array";
        return type.IsGenericType ? WithArguments(type.Name, type) : type.Name;
    }

    private static string WithArguments(string name, Type type) =>
        name[..name.IndexOf('`')] + "Of" + string.Join("And", type.GetGenericArguments().Select(Short));
}
