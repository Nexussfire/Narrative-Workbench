using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace NarrativeWorkbench.ReferenceFormat;

public sealed class NwrefDocument
{
    [JsonConstructor]
    public NwrefDocument(
        NwrefHeader header,
        IReadOnlyList<NwrefIdentityRecord> identities,
        IReadOnlyList<NwrefActorRecord>? actorRecords = null)
    {
        Header = header ?? throw new ArgumentNullException(nameof(header));
        Identities = new ReadOnlyCollection<NwrefIdentityRecord>(
            (identities ?? throw new ArgumentNullException(nameof(identities)))
                .ToArray());
        ActorRecords = new ReadOnlyCollection<NwrefActorRecord>(
            (actorRecords ?? []).ToArray());
    }

    public NwrefHeader Header { get; }

    public IReadOnlyList<NwrefIdentityRecord> Identities { get; }

    public IReadOnlyList<NwrefActorRecord> ActorRecords { get; }
}
