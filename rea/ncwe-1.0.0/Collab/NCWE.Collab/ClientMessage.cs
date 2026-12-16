using System.Text.Json.Serialization;

namespace NCWE.Collab;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type", UnknownDerivedTypeHandling = JsonUnknownDerivedTypeHandling.FailSerialization)]
[JsonDerivedType(typeof(SendOp), "op")]
[JsonDerivedType(typeof(UpdatePresence), "presence")]
[JsonDerivedType(typeof(AcquireLocks), "lock")]
[JsonDerivedType(typeof(ReleaseLocks), "unlock")]
[JsonDerivedType(typeof(SendChat), "chat")]
[JsonDerivedType(typeof(Ping), "ping")]
[JsonDerivedType(typeof(RequestResync), "resync")]
public abstract record ClientMessage;
