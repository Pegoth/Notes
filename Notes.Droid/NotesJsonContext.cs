using System.Text.Json.Serialization;
using Notes.Droid.Bridge;

namespace Notes.Droid;

// Release builds are trimmed, so JSON goes through source-generated metadata
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IncomingMessage))]
[JsonSerializable(typeof(HelloMessage))]
[JsonSerializable(typeof(SignalMessage))]
[JsonSerializable(typeof(InfoResponse))]
public sealed partial class NotesJsonContext : JsonSerializerContext;