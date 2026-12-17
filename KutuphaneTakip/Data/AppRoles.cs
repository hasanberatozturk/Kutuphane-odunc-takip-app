namespace KutuphaneTakip.Data;

// Rol adları tek yerde: [Authorize(Roles = AppRoles.Gorevli)] gibi yerlerde yazım hatasını önler.
public static class AppRoles
{
    public const string Uye = "Uye";
    public const string Gorevli = "Gorevli";
}