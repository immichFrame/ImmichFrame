using ImmichFrame.Core.Immich.Client.Models;
using Microsoft.Kiota.Abstractions.Serialization;

namespace ImmichFrame.Core.Immich;

/// <summary>
/// A <see cref="DateFilterNullable"/> that matches assets where the date is not set: <c>{"eq": null}</c>.
/// The generated serializer skips null values, so <c>Eq = null</c> alone would send <c>{}</c> (no filter).
/// </summary>
public sealed class NullDateFilter : DateFilterNullable
{
    public override void Serialize(ISerializationWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNullValue("eq");
        base.Serialize(writer);
    }
}
