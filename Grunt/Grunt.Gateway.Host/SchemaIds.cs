using System.Text.RegularExpressions;

namespace Surprenant.Grunt.Gateway.Host;

/// <summary>
/// The names of the types in the OpenAPI document, which the TypeScript client's type names come from. A generic type's
/// <see cref="Type.FullName"/> carries each type argument's assembly, version included, so it would change with every
/// .NET release.
/// </summary>
public static partial class SchemaIds
{
    /// <summary>
    /// The full name; for a generic type, e.g. <c>Namespace.ContainerOfByteArrayAndError</c>. A nullable value type is
    /// named as the type it wraps: they share a schema.
    /// </summary>
    public static string For(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsGenericType ? WithArguments(Definition(type).FullName!, type) : type.FullName!.Replace('+', '.');
    }

    // A type argument goes by its short name, unless another type in its assembly shares it: the generator silently merges
    // two schemas with one ID.
    private static string Argument(Type type)
    {
        if (type.IsArray) return Argument(type.GetElementType()!) + "Array";
        var definition = Definition(type);
        var shared = definition.Assembly.GetTypes().Count(other => other.Name == definition.Name) > 1;
        var name = shared ? definition.FullName! : definition.Name;
        return type.IsGenericType ? WithArguments(name, type) : name.Replace('+', '.');
    }

    private static Type Definition(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

    // A class nested in a generic class has the arguments but no arity marker of its own, so markers are removed
    // wherever they are rather than cut at the first one.
    private static string WithArguments(string name, Type type) =>
        ArityMarker().Replace(name, "").Replace('+', '.') + "Of" + string.Join("And", type.GetGenericArguments().Select(Argument));

    [GeneratedRegex(@"`\d+")]
    private static partial Regex ArityMarker();
}
