using System.IO.Pipes;

namespace Killendar.Services;

/// <summary>
/// One Killendar per account. The running one holds a locked file beside the settings, which the system lets go of even
/// after a crash, and listens on a socket only the same account can open. A second launch sends its file there and ends.
/// </summary>
internal sealed class OneInstance(string name) : IDisposable
{
    private FileStream? _lock;
    private NamedPipeServerStream? _server;
    private volatile bool _disposed;
    private static string Folder => Path.Combine(AppPaths.LocalData, "Killendar");
    // Named after the data folder, so a second profile is a second Killendar.
    internal string PipeName => name + "-" + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Folder)))[..16];
    internal bool HandedOver { get; private set; }

    // A second launch can arrive while this one is still starting, before the app listens. What
    // it brought waits here and goes to the first listener, since that launch has already ended.
    private readonly object _gate = new();
    private readonly List<string> _waiting = [];
    private Action<string>? _forwarded;
    internal event Action<string>? Forwarded
    {
        add
        {
            string[] early;
            lock (_gate) { _forwarded += value; early = [.. _waiting]; _waiting.Clear(); }
            foreach (string path in early) value?.Invoke(path);
        }
        remove { lock (_gate) _forwarded -= value; }
    }

    private void Deliver(string path)
    {
        Action<string>? to;
        lock (_gate)
        {
            to = _forwarded;
            if (to == null) { _waiting.Add(path); return; }
        }
        to(path);
    }

    internal bool Claim(string? path)
    {
        Directory.CreateDirectory(Folder);
        try { _lock = new FileStream(Path.Combine(Folder, "running.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
        catch (IOException) { HandedOver = Send(path ?? ""); return false; }
        new Thread(Listen) { IsBackground = true, Name = "second launches" }.Start();
        return true;
    }

    private bool Send(string path)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            // Counted, not a line: a Linux file name can hold a line break.
            using (var write = new BinaryWriter(pipe, System.Text.Encoding.UTF8, leaveOpen: true)) write.Write(path);
            return pipe.ReadByte() == 6;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException) { return false; }
    }

    private void Listen()
    {
        while (!_disposed)
        {
            try
            {
                using var server = _server = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.CurrentUserOnly);
                server.WaitForConnection();
                using var read = new BinaryReader(server, System.Text.Encoding.UTF8, leaveOpen: true);
                string path = read.ReadString();
                Deliver(path);
                server.WriteByte(6);
            }
            catch (Exception) when (_disposed) { return; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        }
    }

    public void Dispose() { _disposed = true; _server?.Dispose(); _lock?.Dispose(); }
}
