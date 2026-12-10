using System.Globalization;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Notes.Persistence.Converters;

/// <summary>
///     Stores date-times as fixed-width UTC ISO 8601 strings, so they also sort correctly as text.
/// </summary>
public class DateTimeStringConverter() : ValueConverter<DateTime, string>(v => v.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                                                                          v => DateTime.Parse(v, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));