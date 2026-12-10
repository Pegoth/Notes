using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Notes.Persistence.Models;

namespace Notes.Persistence.Converters;

/// <summary>
///     Stores a checklist tree as a JSON string.
/// </summary>
public class ChecklistItemsConverter() : ValueConverter<List<ChecklistItem>, string>(v => Serialize(v), v => Deserialize(v))
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string Serialize(List<ChecklistItem> items)
        => JsonSerializer.Serialize(items, JsonOptions);

    public static List<ChecklistItem> Deserialize(string json)
        => JsonSerializer.Deserialize<List<ChecklistItem>>(json, JsonOptions) ?? [];
}

/// <summary>
///     Compares checklist trees by their JSON form, so in-place changes of tracked entities are detected.
/// </summary>
public class ChecklistItemsComparer() : ValueComparer<List<ChecklistItem>?>((a, b) => ToJson(a) == ToJson(b),
                                                                            v => ToJson(v).GetHashCode(),
                                                                            v => v == null
                                                                                     ? null
                                                                                     : ChecklistItemsConverter.Deserialize(ChecklistItemsConverter.Serialize(v)))
{
    private static string ToJson(List<ChecklistItem>? items)
        => items is null
               ? ""
               : ChecklistItemsConverter.Serialize(items);
}