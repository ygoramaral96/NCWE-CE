using System.Text.Json.Serialization;

namespace NCWE.Collab;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(Welcome), "welcome")]
[JsonDerivedType(typeof(ParticipantJoined), "joined")]
[JsonDerivedType(typeof(ParticipantLeft), "left")]
[JsonDerivedType(typeof(OpApplied), "op")]
[JsonDerivedType(typeof(OpRejected), "op_rejected")]
[JsonDerivedType(typeof(PresenceChanged), "presence")]
[JsonDerivedType(typeof(LocksChanged), "locks")]
[JsonDerivedType(typeof(LockResult), "lock_result")]
[JsonDerivedType(typeof(ChatPosted), "chat")]
[JsonDerivedType(typeof(RoleChanged), "role_changed")]
[JsonDerivedType(typeof(SessionUpdated), "session_updated")]
[JsonDerivedType(typeof(SnapshotAvailable), "snapshot")]
[JsonDerivedType(typeof(SnapshotRequested), "snapshot_requested")]
[JsonDerivedType(typeof(ResyncRequired), "resync_required")]
[JsonDerivedType(typeof(ReplayDone), "replay_done")]
[JsonDerivedType(typeof(Kicked), "kicked")]
[JsonDerivedType(typeof(SessionClosed), "session_closed")]
[JsonDerivedType(typeof(LiveError), "error")]
[JsonDerivedType(typeof(Pong), "pong")]
public abstract record ServerMessage;
