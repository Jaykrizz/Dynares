using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DynaRes.Infrastructure.Persistence;

internal sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    value => value,
    value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
