using OpenVSRO.SMC.Core;

namespace OpenVSRO.SMC.UI;

// The login dialog (IDD_LOGIN, 140 x 102 dialog units): user ID, password, SSNumber2 and the
// protocol version (read only).
public sealed class LoginForm : Form
{
    private readonly TextBox _id;
    private readonly TextBox _password;
    private readonly TextBox _ssNumber2;

    public string UserId => _id.Text;
    public string Password => _password.Text;
    public string SSNumber2 => _ssNumber2.Text;

    public LoginForm()
    {
        Dlu d = Dlu.Default;
        Text = "Login";
        Font = Dlu.DefaultFont;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = d.Size(140, 102);

        _id = d.Edit(this, 58, 9, 75, 14);
        _password = d.Edit(this, 58, 26, 75, 14, bPassword: true);
        _ssNumber2 = d.Edit(this, 58, 43, 75, 14, bPassword: true);
        Button ok = d.Button(this, "OK", 31, 81, 50, 14);
        ok.DialogResult = DialogResult.OK;
        Button cancel = d.Button(this, "Cancel", 83, 81, 50, 14);
        cancel.DialogResult = DialogResult.Cancel;
        d.Label(this, "UserID", 13, 12, 40, 8);
        d.Label(this, "Password", 13, 29, 40, 8);
        d.Label(this, "SSNumber2", 13, 46, 44, 8);
        d.Label(this, "Protocol Version", 13, 62, 58, 8);
        TextBox version = d.Edit(this, 72, 60, 61, 14, bReadOnly: true);
        version.Text = SmcProcess.ProtocolVersion.ToString();
        version.TextAlign = HorizontalAlignment.Center;
        AcceptButton = ok;
        CancelButton = cancel;
    }
}
