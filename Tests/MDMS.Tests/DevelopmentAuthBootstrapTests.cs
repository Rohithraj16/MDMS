using MDMS.API.Controllers;
using MDMS.API.Security;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Xunit;

namespace MDMS.Tests;

public sealed class DevelopmentAuthBootstrapTests
{
    [Fact]
    public void BootstrapController_IsNotDiscoveredOutsideDevelopment()
    {
        var feature = GetControllerFeature(isDevelopment: false);

        Assert.DoesNotContain(
            feature.Controllers,
            controller => controller.AsType() == typeof(DevelopmentAuthController));
    }

    [Fact]
    public void BootstrapController_IsDiscoveredInDevelopment()
    {
        var feature = GetControllerFeature(isDevelopment: true);

        Assert.Contains(
            feature.Controllers,
            controller => controller.AsType() == typeof(DevelopmentAuthController));
    }

    [Fact]
    public void BootstrapController_IsNotDiscoveredWhenDevAuthFlagDisabled()
    {
        var feature = GetControllerFeature(isDevelopment: true, enableDevAuth: false);

        Assert.DoesNotContain(
            feature.Controllers,
            controller => controller.AsType() == typeof(DevelopmentAuthController));
    }

    private static ControllerFeature GetControllerFeature(bool isDevelopment, bool enableDevAuth = true)
    {
        var manager = new ApplicationPartManager();
        manager.ApplicationParts.Add(new AssemblyPart(typeof(DevelopmentAuthController).Assembly));
        manager.FeatureProviders.Add(new ControllerFeatureProvider());
        manager.FeatureProviders.Add(new DevelopmentOnlyControllerFeatureProvider(isDevelopment, enableDevAuth));

        var feature = new ControllerFeature();
        manager.PopulateFeature(feature);
        return feature;
    }
}
