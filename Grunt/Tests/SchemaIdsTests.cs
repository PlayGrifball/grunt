using Surprenant.Grunt.Gateway.Host;
using Surprenant.Grunt.Models;

namespace Tests;

public class SchemaIdsTests
{
    [Test]
    public void APlainTypeKeepsItsFullName() =>
        Assert.That(SchemaIds.For(typeof(HaloApiErrorContainer)), Is.EqualTo("Surprenant.Grunt.Models.HaloApiErrorContainer"));

    [Test]
    public void ANullableValueTypeIsNamedAsTheTypeItWraps() =>
        Assert.That(SchemaIds.For(typeof(Surprenant.Grunt.Models.HaloInfinite.GameVariantCategory?)),
            Is.EqualTo("Surprenant.Grunt.Models.HaloInfinite.GameVariantCategory"));

    [Test]
    public void AGenericTypeNamesItsArgumentsWithoutAssembliesOrVersions() =>
        Assert.That(SchemaIds.For(typeof(HaloApiResultContainer<byte[], HaloApiErrorContainer>)),
            Is.EqualTo("Surprenant.Grunt.Models.HaloApiResultContainerOfByteArrayAndHaloApiErrorContainer"));

    [Test]
    public void ANestedGenericArgumentIsNamedTheSameWay() =>
        Assert.That(SchemaIds.For(typeof(HaloApiResultContainer<List<string>, HaloApiErrorContainer>)),
            Is.EqualTo("Surprenant.Grunt.Models.HaloApiResultContainerOfListOfStringAndHaloApiErrorContainer"));

    [Test]
    public void AnArgumentWhoseNameIsSharedKeepsItsNamespace()
    {
        var first = SchemaIds.For(typeof(List<Surprenant.Grunt.Models.HaloInfinite.Medal>));
        var second = SchemaIds.For(typeof(List<Surprenant.Grunt.Models.HaloInfinite.Medals.Medal>));

        Assert.That(first, Is.EqualTo("System.Collections.Generic.ListOfSurprenant.Grunt.Models.HaloInfinite.Medal"));
        Assert.That(second, Is.EqualTo("System.Collections.Generic.ListOfSurprenant.Grunt.Models.HaloInfinite.Medals.Medal"));
    }

    [Test]
    public void AClassNestedInAGenericClassKeepsItsOwnName()
    {
        Assert.That(SchemaIds.For(typeof(Outer<int>.SchemaInner)), Is.EqualTo("Tests.SchemaIdsTests.Outer.SchemaInnerOfInt32"));
        Assert.That(SchemaIds.For(typeof(List<Outer<int>.SchemaInner>)), Is.EqualTo("System.Collections.Generic.ListOfSchemaInnerOfInt32"));
    }

    private static class Outer<T>
    {
        public sealed class SchemaInner;
    }
}
