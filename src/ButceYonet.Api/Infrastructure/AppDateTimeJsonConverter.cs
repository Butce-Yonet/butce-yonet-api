using System.Text.Json;
using System.Text.Json.Serialization;
using ButceYonet.Application.Application.Shared;

namespace ButceYonet.Api.Infrastructure;

/// <summary>
/// İstek gövdesindeki tarihleri uygulama duvar saatine (Europe/Istanbul) çevirir: "...Z" ya da offset'li
/// değerler dönüştürülür, offset'siz değerler olduğu gibi kalır. Yazarken varsayılan ISO 8601 formatı kullanılır.
/// System.Text.Json bu converter'ı DateTime? için de otomatik kullanır.
/// </summary>
public class AppDateTimeJsonConverter : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return AppTime.ToLocal(reader.GetDateTime());
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}
