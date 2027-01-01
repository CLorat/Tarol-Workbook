using System.Text.Json.Serialization;

namespace Workbook.Hosting;

/// <summary>What the model's JSON context lacks for the check assets' OpenAPI document (WS-43).</summary>
[JsonSerializable(typeof(DateOnly))]
internal sealed partial class AssetJson : JsonSerializerContext;
