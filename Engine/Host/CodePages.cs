#if !NETFRAMEWORK
using System.Runtime.CompilerServices;
using System.Text;

namespace Killendar.Services
{
    /// <summary>
    /// Older calendar files and invitations arrive in Windows code pages such as 1252. .NET
    /// Framework always knows them; modern .NET knows them once its provider is registered.
    /// </summary>
    internal static class CodePages
    {
#pragma warning disable CA2255   // A host cannot forget this one, and every reader needs it.
        [ModuleInitializer]
#pragma warning restore CA2255
        internal static void Register() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }
}
#endif
