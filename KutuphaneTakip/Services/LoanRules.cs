using KutuphaneTakip.Models;

namespace KutuphaneTakip.Services;

/// <summary>Ödünç kaydının durumu. (Adı LoanStatus değil, çünkü Aşama 6'daki LoanStatus bileşeniyle çakışırdı.)</summary>

public enum LoanState
{
    Active,
    Overdue,
    Returned,
}

/// <summary>
/// Ödünç süresiyle ilgili kurallar tek yerde. Veritabanına dokunmaz;
/// yalnızca tarihlere bakar, bu yüzden testlerde kolayca denenir.
/// </summary>

public static class LoanRules
{
    public const int LoanPeriodDays = 14;
    public const int ExtensionDays = 7;

    public static LoanState GetState(LoanDates dates, DateTime nowUtc)
    {
        if (dates.ReturnedAt is not null)
        {
            return LoanState.Returned;
        }

        return nowUtc > dates.DueAt ? LoanState.Overdue : LoanState.Active;
    }

    /// <summary>Uzatma yapılamıyorsa nedenini döndürür; yapılabiliyorsa null.</summary>

    public static string? GetExtensionError(LoanDates dates, DateTime nowUtc) =>
        GetState(dates, nowUtc) switch
        {
            LoanState.Returned => "İade edilmiş bir kayıt uzatılamaz.",
            LoanState.Overdue => "Teslim tarihi geçmiş bir kayıt uzatılamaz.",
            _ when dates.IsExtended => "Bu kayıt daha önce uzatıldı; ikinci kez uzatılamaz.",
            _ => null,
        };
}