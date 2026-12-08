using Surprenant.Grunt.Gateway.Host;
using Surprenant.Grunt.Models;

namespace Tests;

public class SchemaIdsTests
{
    [Test]
    public void APlainTypeKeepsItsFullName() =>
        Assert.That(SchemaIds.For(typeof(HaloApiErrorContainer)), Is.EqualTo("Surprenant.Grunt.Models.HaloApiErrorContainer"));

    [Test]
    public void AGenericTypeNamesItsArgumentsWithoutAssembliesOrVersions() =>
        Assert.That(SchemaIds.For(typeof(HaloApiResultContainer<byte[], HaloApiErrorContainer>)),
            Is.EqualTo("Surprenant.Grunt.Models.HaloApiResultContainerOfByteArrayAndHaloApiErrorContainer"));

    [Test]
    public void ANestedGenericArgumentIsNamedTheSameWay() =>
        Assert.That(SchemaIds.For(typeof(HaloApiResultContainer<List<string>, HaloApiErrorContainer>)),
            Is.EqualTo("Surprenant.Grunt.Models.HaloApiResultContainerOfListOfStringAndHaloApiErrorContainer"));
}
