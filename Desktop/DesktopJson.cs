using System.Text.Json.Serialization;

namespace Oonmo;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(RecoveryHeader))]
[JsonSerializable(typeof(WindowSettings.SavedWindow))]
[JsonSerializable(typeof(string[]))]
[JsonSerializable(typeof(DiagramRequest))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(double))]
internal sealed partial class DesktopJson : JsonSerializerContext;
