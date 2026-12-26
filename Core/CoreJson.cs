using System.Text.Json.Serialization;

namespace Oonmo;

[JsonSourceGenerationOptions(GenerationMode = JsonSourceGenerationMode.Metadata,
    RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(RecoveryFormat.Body))]
[JsonSerializable(typeof(RecoveryFormat.OldBody))]
internal sealed partial class CoreJson : JsonSerializerContext;
