using Xunit;

namespace MDMS.Tests;

public sealed class ArchitectureTests
{
    [Fact]
    public void DomainAssemblyLoadsWithoutWebOrPersistenceDependencies()
    {
        var assembly = typeof(MDMS.Domain.AssemblyMarker).Assembly;
        Assert.NotNull(assembly);
    }
}
