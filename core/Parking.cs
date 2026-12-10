using System.Globalization;

namespace Valet;

public sealed partial class ValetService
{
    public Snapshot ReadParking()
    {
        lock (gate)
        {
            Actor();
            return new([.. store.Current.Spots], [.. store.Current.Visits]);
        }
    }

    public Snapshot ReadParkingForExport()
    {
        lock (gate)
        {
            Actor(admin: true);
            return ReadParking();
        }
    }

    public void AddSpot(string id, string section, string kind)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            id = id.Trim().ToUpperInvariant();
            section = section.Trim().ToUpperInvariant();
            Require(id.Length is > 0 and <= 40 && section.Length is > 0 and <= 40 &&
                kind is "delantero" or "trasero" or "accesible", "Cajón inválido.");
            Require(!store.Current.Spots.Any(spot => spot.id == id), "El cajón ya existe.");
            var next = store.Copy();
            next.Spots.Add(new(id, section, kind));
            Audit(next, actor.Id, id, "Crear cajón");
            store.Commit(next);
        }
    }

    public Visit RegisterEntry(Entry entry)
    {
        lock (gate)
        {
            var actor = Actor();
            Require(!string.IsNullOrWhiteSpace(entry.Model) && !string.IsNullOrWhiteSpace(entry.Damage),
                "Modelo y daños son obligatorios.");
            Require(new[] { entry.Model, entry.Plates, entry.Color, entry.Suite, entry.Guest, entry.Damage, entry.Notes }
                .All(value => value.Length <= 1000), "Los campos del vehículo admiten hasta 1000 caracteres.");
            Require(store.Current.Spots.Any(spot => spot.id == entry.Spot), "El cajón no existe.");
            Require(!store.Current.Visits.Any(visit => visit.spot == entry.Spot && visit.IsActive), "El cajón está ocupado.");
            var next = store.Copy();
            ulong sequence = next.Sequence;
            string folio;
            do
            {
                sequence = checked(sequence + 1);
                folio = "VP-" + sequence.ToString("D8", CultureInfo.InvariantCulture);
            }
            while (next.Visits.Any(visit => visit.folio == folio));

            var visit = new Visit(Guid.NewGuid().ToString("N"), entry.Spot, folio, entry.Model.Trim(),
                entry.Plates.Trim(), entry.Color.Trim(), entry.Suite.Trim(), entry.Guest.Trim(),
                entry.Damage.Trim(), entry.Notes.Trim(), actor.Id, Timestamp, "", "");
            next.Visits.Add(visit);
            store.Commit(next with { Sequence = sequence });
            return visit;
        }
    }

    public void RegisterExit(string id)
    {
        lock (gate)
        {
            var actor = Actor();
            var next = store.Copy();
            int index = next.Visits.FindIndex(visit => visit.id == id && visit.IsActive);
            Require(index >= 0, "El vehículo no tiene una entrada activa.");
            next.Visits[index] = next.Visits[index] with { @out = Timestamp, releasedBy = actor.Id };
            store.Commit(next);
        }
    }

    public string RequestCancellation(string id, string reason)
    {
        lock (gate)
        {
            var actor = Actor();
            ValidateReason(reason);
            FindUncancelledVisit(store.Current, id);
            var next = store.Copy();
            var previous = next.Approvals.Find(approval => approval.VisitId == id &&
                approval.Requester == actor.Id && approval.Admin is null);
            if (previous is not null)
                return previous.Id;
            var request = new Approval(Guid.NewGuid().ToString("N"), id, actor.Id, reason.Trim(), Timestamp);
            next.Approvals.Add(request);
            store.Commit(next);
            return request.Id;
        }
    }

    public PendingApproval[] PendingApprovals()
    {
        lock (gate)
        {
            Actor(admin: true);
            var state = store.Current;
            return (from request in state.Approvals
                where request.Admin is null
                join visit in state.Visits on request.VisitId equals visit.id
                select new PendingApproval(request.Id, visit.folio, request.Requester, request.Reason,
                    visit.Status, visit.spot, request.Created)).ToArray();
        }
    }

    public void ApproveCancellation(string id)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            var request = store.Current.Approvals.Find(approval => approval.Id == id && approval.Admin is null)
                ?? throw new InvalidOperationException("La solicitud ya se resolvió o no existe.");
            ApplyCancellation(request.VisitId, request.Reason, request.Requester, actor.Id);
        }
    }

    public void CancelVisit(string id, string reason)
    {
        lock (gate)
        {
            var actor = Actor(admin: true);
            ValidateReason(reason);
            ApplyCancellation(id, reason.Trim(), actor.Id, actor.Id);
        }
    }

    public Visit[] CancellationHistory()
    {
        lock (gate)
        {
            Actor(admin: true);
            return store.Current.Visits.Where(visit => !string.IsNullOrEmpty(visit.cancelled)).ToArray();
        }
    }

    private static void ValidateReason(string reason) =>
        Require(reason.Trim().Length >= 5 && reason.Length <= 500, "Introduzca un motivo de 5 a 500 caracteres.");

    private static int FindUncancelledVisit(State state, string id)
    {
        int index = state.Visits.FindIndex(visit => visit.id == id && string.IsNullOrEmpty(visit.cancelled));
        Require(index >= 0, "El registro no está disponible.");
        return index;
    }

    private void ApplyCancellation(string id, string reason, string requester, string admin)
    {
        var next = store.Copy();
        int index = FindUncancelledVisit(next, id);
        next.Visits[index] = next.Visits[index] with
        {
            cancelled = Timestamp,
            cancelReason = reason,
            cancelRequester = requester,
            cancelBy = admin
        };
        for (int i = 0; i < next.Approvals.Count; i++)
        {
            var approval = next.Approvals[i];
            if (approval.VisitId == id && approval.Admin is null)
                next.Approvals[i] = approval with { Admin = admin };
        }
        store.Commit(next);
    }
}
