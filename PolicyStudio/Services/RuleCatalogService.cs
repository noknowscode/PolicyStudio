using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using PolicyStudio.Models;

namespace PolicyStudio.Services;

/// <summary>
/// Seeded graph = the validated prototype:
/// Start → amount ≤ 5000 → policy active → risk &lt; 60 → Approve / Review / Decline.
/// </summary>
public sealed class RuleCatalogService : IRuleCatalogService
{
    public static readonly NodeId StartId = new("start");
    public static readonly NodeId AmountId = new("c-amount");
    public static readonly NodeId PolicyId = new("c-policy");
    public static readonly NodeId RiskId = new("c-risk");
    public static readonly NodeId ApproveId = new("o-approve");
    public static readonly NodeId ReviewId = new("o-review");
    public static readonly NodeId DeclineId = new("o-decline");

    private static readonly RuleGraph SeededGraph = new(
        Nodes:
        [
            new RuleNode(StartId, NodeKind.Start, "Start"),
            new RuleNode(AmountId, NodeKind.Condition, "Amount ≤ $5,000", new Condition(ConditionField.Amount, ConditionOperator.LessThanOrEqual, 5000m)),
            new RuleNode(PolicyId, NodeKind.Condition, "Policy active?", new Condition(ConditionField.PolicyActive, ConditionOperator.IsTrue, 0m)),
            new RuleNode(RiskId, NodeKind.Condition, "Risk < 60", new Condition(ConditionField.RiskScore, ConditionOperator.LessThan, 60m)),
            new RuleNode(ApproveId, NodeKind.Outcome, "Auto-Approve"),
            new RuleNode(ReviewId, NodeKind.Outcome, "Manual Review"),
            new RuleNode(DeclineId, NodeKind.Outcome, "Decline"),
        ],
        Edges:
        [
            new RuleEdge(StartId, AmountId),
            new RuleEdge(AmountId, PolicyId, WhenPass: true),
            new RuleEdge(AmountId, ReviewId, WhenPass: false),
            new RuleEdge(PolicyId, RiskId, WhenPass: true),
            new RuleEdge(PolicyId, DeclineId, WhenPass: false),
            new RuleEdge(RiskId, ApproveId, WhenPass: true),
            new RuleEdge(RiskId, ReviewId, WhenPass: false),
        ]);

    private static readonly ImmutableArray<TestCase> SeededCases =
    [
        new TestCase("Claim A", 1840m, PolicyActive: true, RiskScore: 22),
        new TestCase("Claim B", 12500m, PolicyActive: true, RiskScore: 35),
        new TestCase("Claim C", 560m, PolicyActive: false, RiskScore: 18),
    ];

    public ValueTask<RuleGraph> LoadGraph(CancellationToken ct) => new(SeededGraph);

    public ValueTask<ImmutableArray<TestCase>> LoadCases(CancellationToken ct) => new(SeededCases);

    public ValueTask<TestCase> DefaultCase(CancellationToken ct) => new(SeededCases[0]);
}
