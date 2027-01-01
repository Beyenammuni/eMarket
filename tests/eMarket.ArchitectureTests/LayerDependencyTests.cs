namespace eMarket.ArchitectureTests;

public class LayerDependencyTests
{
    [Theory]
    [InlineData("eMarket.Domain", "eMarket.SharedKernel")]
    [InlineData("eMarket.Application", "eMarket.Domain,eMarket.SharedKernel")]
    public void InnerLayersOnlyDependOnInnerProjectAssemblies(string layer, string permitted)
    {
        var allowed = permitted.Split(',');
        var references = System.Reflection.Assembly.Load(layer).GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name.StartsWith("eMarket.", StringComparison.Ordinal));

        Assert.NotEmpty(references);
        Assert.All(references, name => Assert.Contains(name, allowed));
    }
}
