namespace PolicyStudio.Models;

public enum AuditKind
{
    Pass,
    Fail,
    Decision,
    Error,
}

/// <summary>One line of the audit trail. The audit panel is the accessible mirror of the canvas.</summary>
public sealed record AuditEntry(string Time, string Detail, AuditKind Kind);
