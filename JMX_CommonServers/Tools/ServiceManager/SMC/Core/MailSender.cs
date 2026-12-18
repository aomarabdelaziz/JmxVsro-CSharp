using System.Runtime.InteropServices;
using OpenVSRO.BSNet;

namespace OpenVSRO.SMC.Core;

// MailSender.dll (32-bit) of the console's folder: SendMail (cdecl) with the sender, the
// recipient, the blind copies (";" between them), the subject and the text.
public sealed class MailSender : IDisposable
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SendMailProc(byte[] originator, byte[] recipient, byte[] blindCopy, byte[] subject, byte[] text);

    private nint _module;
    private SendMailProc? _sendMail;

    public bool IsLoaded => _sendMail != null;

    // "cannot load" / "cannot find" are logged with the caller's suffix.
    public bool Load(string directory, string disabledText)
    {
        if (!NativeLibrary.TryLoad(Path.Combine(directory, "MailSender.dll"), out _module))
        {
            SmcLog.Write(SmcLog.Fatal, $"cannot load MailSender.dll : {disabledText}");
            return false;
        }
        if (!NativeLibrary.TryGetExport(_module, "SendMail", out nint proc))
        {
            SmcLog.Write(SmcLog.Fatal, $"cannot find SendMail Procedure : {disabledText}");
            return false;
        }
        _sendMail = Marshal.GetDelegateForFunctionPointer<SendMailProc>(proc);
        return true;
    }

    private static byte[] Z(string text)
    {
        byte[] bytes = Ansi.Encoding.GetBytes(text);
        Array.Resize(ref bytes, bytes.Length + 1);
        return bytes;
    }

    public void Send(string originator, string recipient, string blindCopy, string subject, string text) =>
        _sendMail?.Invoke(Z(originator), Z(recipient), Z(blindCopy), Z(subject), Z(text));

    public void Dispose()
    {
        _sendMail = null;
        if (_module != 0)
        {
            NativeLibrary.Free(_module);
            _module = 0;
        }
    }
}
