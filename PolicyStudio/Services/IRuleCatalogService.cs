using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using PolicyStudio.Models;

namespace PolicyStudio.Services;

/// <summary>Seeded claim-approval graph + test cases (Phase B: JSON load/save).</summary>
public interface IRuleCatalogService
{
    ValueTask<RuleGraph> LoadGraph(CancellationToken ct);

    ValueTask<ImmutableArray<TestCase>> LoadCases(CancellationToken ct);

    ValueTask<TestCase> DefaultCase(CancellationToken ct);
}
