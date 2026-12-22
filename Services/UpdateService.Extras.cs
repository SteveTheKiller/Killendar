namespace Killendar.Services
{
    /// <summary>Killendar's part of the shared updater (UpdateService.cs).</summary>
    internal static partial class UpdateService
    {
        // The new version puts itself in place, without PowerShell (FinishUpdate.cs).
        static partial void ChooseUpdateTarget(UpdateTarget target) => target.FinishesItself = true;
    }
}
