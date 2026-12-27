namespace Killendar.Shell
{
    // APP-OWNED: Killendar's side of the family window card (Shell/SystemMenu.cs).
    public partial class MainWindow
    {
        // Handle Windows' access letters (R, M, S, N, X, C) while the card is open.
        partial void UseSystemMenuAccessKeys(ref bool use) => use = true;
    }
}
