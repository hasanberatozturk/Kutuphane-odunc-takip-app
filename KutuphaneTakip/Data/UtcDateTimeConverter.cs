using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace KutuphaneTakip.Data;

// SQLite tarihleri metin olarak saklar ve geri okurken DateTime.Kind bilgisini kaybeder (Unspecified).
// Bu dönüştürücü okunan her tarihi UTC olarak işaretler; yazarken yerel saat gelirse UTC'ye çevirir.
public class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.Kind == DateTimeKind.Local ? v.ToUniversalTime() : v,
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));