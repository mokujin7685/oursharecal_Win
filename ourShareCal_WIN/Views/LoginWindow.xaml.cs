using System.Windows;
using ourShareCal_WIN.Core;

namespace ourShareCal_WIN.Views;

public partial class LoginWindow : Window
{
    public bool Succeeded { get; private set; }
    string? mfaToken;

    public LoginWindow()
    {
        InitializeComponent();
        EmailBox.Text = AppSettings.Current.LastEmail ?? "";
        Loaded += (_, _) =>
        {
            if (string.IsNullOrEmpty(EmailBox.Text)) EmailBox.Focus();
            else PasswordBox.Focus();
        };
    }

    async void OnLogin(object sender, RoutedEventArgs e)
    {
        ShowError(null);
        LoginButton.IsEnabled = false;
        try
        {
            LoginResult r;
            if (mfaToken == null)
            {
                var email = EmailBox.Text.Trim();
                if (email.Length == 0 || PasswordBox.Password.Length == 0)
                {
                    ShowError("이메일과 비밀번호를 입력해 주세요.");
                    return;
                }
                r = await ApiClient.Instance.Login(email, PasswordBox.Password);
                AppSettings.Current.LastEmail = email;
                AppSettings.Current.Save();
                if (r.MfaRequired)
                {
                    mfaToken = r.MfaToken;
                    CredPanel.Visibility = Visibility.Collapsed;
                    MfaPanel.Visibility = Visibility.Visible;
                    LoginButton.Content = "확인";
                    CodeBox.Focus();
                    return;
                }
            }
            else
            {
                var code = CodeBox.Text.Trim().Replace(" ", "");
                if (code.Length == 0)
                {
                    ShowError("코드를 입력해 주세요.");
                    return;
                }
                r = await ApiClient.Instance.LoginMfa(mfaToken, code);
            }
            await Session.CompleteLoginAsync(r);
            Succeeded = true;
            Close();
        }
        catch (ApiException ex)
        {
            // 2단계 인증 시간이 지나면 처음부터
            if (mfaToken != null && ex.Code is "MFA_EXPIRED" or "TOO_MANY_ATTEMPTS")
            {
                mfaToken = null;
                CredPanel.Visibility = Visibility.Visible;
                MfaPanel.Visibility = Visibility.Collapsed;
                LoginButton.Content = "로그인";
            }
            ShowError(ex.Message);
        }
        finally
        {
            LoginButton.IsEnabled = true;
        }
    }

    void ShowError(string? message)
    {
        ErrorText.Text = message ?? "";
        ErrorText.Visibility = message == null ? Visibility.Collapsed : Visibility.Visible;
    }

    void OnSignup(object sender, RoutedEventArgs e) => Shell.Open($"{ApiClient.WebUrl}/signup");
    void OnFindPassword(object sender, RoutedEventArgs e) => Shell.Open($"{ApiClient.WebUrl}/find-password");
}
