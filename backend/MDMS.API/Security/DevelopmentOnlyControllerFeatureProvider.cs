using System.Reflection;
using MDMS.API.Controllers;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace MDMS.API.Security;

public sealed class DevelopmentOnlyControllerFeatureProvider(bool isDevelopment)
    : IApplicationFeatureProvider<ControllerFeature>
{
    public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
    {
        if (!isDevelopment)
            feature.Controllers.Remove(typeof(DevelopmentAuthController).GetTypeInfo());
    }
}
