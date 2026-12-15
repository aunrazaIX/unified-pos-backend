using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using UnifiedPOS.API.Controllers;
using Xunit;

namespace UnifiedPOS.Tests;

public class DrawerRouteTests
{
    [Fact]
    public void DrawerOpenAndCloseRoutesAreNotExposed()
    {
        var alphaPosts = typeof(AlphaController).GetMethods().SelectMany(x => x.GetCustomAttributes<HttpPostAttribute>()).Select(x => x.Template).ToArray();
        Assert.DoesNotContain("registers/{registerId:guid}/shifts", alphaPosts);
        Assert.DoesNotContain("shifts/{id:guid}/close", alphaPosts);
        var legacyPosts = typeof(RegistersController).GetMethods().SelectMany(x => x.GetCustomAttributes<HttpPostAttribute>()).Select(x => x.Template).ToArray();
        Assert.DoesNotContain((string?)null, legacyPosts);
        Assert.DoesNotContain("{id:guid}/close", legacyPosts);
    }
}
