using System.Text;

namespace Killendar.Services
{
    /// <summary>
    /// Older calendar files and invitations arrive in Windows code pages such as 1252. .NET
    /// Framework always knows them; modern .NET knows them once its provider is registered, which
    /// happens before the first one is asked for here. So ask here, not Encoding.GetEncoding.
    /// </summary>
    internal static class CodePages
    {
#if !NETFRAMEWORK
        static CodePages() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
        internal static Encoding Get(int page) => Encoding.GetEncoding(page);
        internal static Encoding Get(string charset) => Encoding.GetEncoding(charset);
    }
}
