using UnifiedPOS.Domain.Loyalty;
using System.Reflection;

namespace UnifiedPOS.Tests.Loyalty;

public class DomainAssemblyTests
{
    // CLAUDE.md rule 5: UnifiedPOS.Domain has no I/O and no package references beyond the BCL.
    [Fact]
    public void Domain_references_only_the_base_class_library()
    {
        var domain = Assembly.Load("UnifiedPOS.Domain");

        var references = domain.GetReferencedAssemblies().Select(a => a.Name!).ToList();

        references.Should().OnlyContain(name =>
            name == "System.Runtime" || name.StartsWith("System.", StringComparison.Ordinal) || name == "netstandard");
    }
}
