namespace Valet;

public sealed record Spot(string id, string section, string kind);
public sealed record Visit(string id, string spot, string folio, string model, string plates,
    string color, string suite, string guest, string damage, string notes, string employee,
    string @in, string @out, string releasedBy, string? cancelled = null,
    string? cancelReason = null, string? cancelBy = null, string? cancelRequester = null)
{
    public bool IsActive => string.IsNullOrEmpty(cancelled) && string.IsNullOrEmpty(@out);
    public string Status => !string.IsNullOrEmpty(cancelled) ? "Cancelado" : IsActive ? "Ocupado" : "Retirado";
}

public sealed record Snapshot(Spot[] spots, Visit[] visits);
public sealed record Entry(string Spot, string Model, string Plates, string Color,
    string Suite, string Guest, string Damage, string Notes);
public sealed record UserView(string Id, string Code, string DisplayName, string Role,
    bool Root, bool Recovery, bool Disabled, bool CanDelete)
{
    public bool Protected => Root || Recovery;
}

public enum LoginStep { SignedIn, ChangePassword, Otp }
public sealed record LoginResult(LoginStep Step, UserView? User = null);
public sealed record AccountAudit(string At, string Actor, string Target, string Action);
public sealed record PendingApproval(string Id, string Folio, string Requester, string Reason,
    string State, string Spot, string Created);

public sealed class SessionExpiredException() : InvalidOperationException("La sesión terminó. Inicie sesión.");

internal sealed record Account(string Id, string Code, string DisplayName, string Role,
    string Salt, string Hash, bool MustChange = true, bool Disabled = false, bool CanDelete = false,
    string? ProtectedOtp = null, long LastOtp = 0)
{
    public bool Root => Id == "1";
    public bool Recovery => Id == "0000";
    public bool Protected => Root || Recovery;
    public UserView View => new(Id, Code, DisplayName, Role, Root, Recovery, Disabled,
        CanDelete || Protected);
}

internal sealed record Approval(string Id, string VisitId, string Requester, string Reason,
    string Created, string? Admin = null);

internal sealed record State(int Schema, ulong Sequence, List<Spot> Spots, List<Visit> Visits,
    List<Account> Accounts, List<Approval> Approvals, List<AccountAudit> Audit,
    List<DateTimeOffset> LoginFailures)
{
    public static State Empty() => new(1, 0, [], [], [], [], [], []);
}
