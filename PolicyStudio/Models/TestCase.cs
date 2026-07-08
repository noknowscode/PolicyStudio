using System.Globalization;

namespace PolicyStudio.Models;

public sealed record TestCase(string Name, decimal Amount, bool PolicyActive, int RiskScore)
{
    /// <summary>Picker label, e.g. "Claim A · $1,840".</summary>
    public string Display => string.Create(
        CultureInfo.InvariantCulture,
        $"{Name} · ${Amount:N0}{(PolicyActive ? string.Empty : " · expired")}");
}
