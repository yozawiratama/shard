using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Shard.AspNetCore;
internal sealed class Int64StringConverter:JsonConverter<long>
{
    public override long Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)=>reader.TokenType==JsonTokenType.String&&long.TryParse(reader.GetString(),NumberStyles.Integer,CultureInfo.InvariantCulture,out var value)?value:throw new JsonException("Int64 input must be an invariant string.");
    public override void Write(Utf8JsonWriter writer,long value,JsonSerializerOptions options)=>writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}
internal sealed class DecimalStringConverter:JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)=>reader.TokenType==JsonTokenType.String&&decimal.TryParse(reader.GetString(),NumberStyles.Float,CultureInfo.InvariantCulture,out var value)?value:throw new JsonException("Decimal input must be an invariant string.");
    public override void Write(Utf8JsonWriter writer,decimal value,JsonSerializerOptions options)=>writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}
internal sealed class UInt64StringConverter:JsonConverter<ulong>
{
    public override ulong Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)=>reader.TokenType==JsonTokenType.String&&ulong.TryParse(reader.GetString(),NumberStyles.None,CultureInfo.InvariantCulture,out var value)?value:throw new JsonException("UInt64 input must be an invariant string.");
    public override void Write(Utf8JsonWriter writer,ulong value,JsonSerializerOptions options)=>writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
}
