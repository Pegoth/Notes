using System.Text.Json.Serialization;
using Notes.Droid.Bridge;
using Notes.Droid.Update;
using Notes.Droid.Widgets;

namespace Notes.Droid;

// Release builds are trimmed, so JSON goes through source-generated metadata
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(IncomingMessage))]
[JsonSerializable(typeof(HelloMessage))]
[JsonSerializable(typeof(OpenMessage))]
[JsonSerializable(typeof(OpenShareMessage))]
[JsonSerializable(typeof(SignalMessage))]
[JsonSerializable(typeof(InfoResponse))]
[JsonSerializable(typeof(ErrorResponse))]
[JsonSerializable(typeof(WidgetResponse))]
[JsonSerializable(typeof(WidgetCacheData))]
[JsonSerializable(typeof(List<GitHubRelease>))]
public sealed partial class NotesJsonContext : JsonSerializerContext;