using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>로그인 (웹 app/login.js): 이메일·비밀번호 / 2단계 인증 / 카카오 / 회원가입 / 비밀번호 찾기</summary>
public class LoginWindow : Window
{
    public bool Succeeded { get; private set; }
    readonly Border card = new();
    readonly Grid overlay = new() { Visibility = Visibility.Collapsed };
    string? mfaToken;
    static Palette P => ThemeManager.Current;

    public LoginWindow()
    {
        Title = "우리 공유 캘린더 - 로그인";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.CanMinimize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = K.Font;
        Icon = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/app.ico"));
        Background = Palette.B(P.Surface);
        var root = new Grid { MinHeight = 600 };
        card.Margin = new Thickness(24);
        root.Children.Add(card);
        root.Children.Add(overlay);
        Content = root;
        Modal.Host = overlay;
        Closed += (_, _) => { if (Modal.Host == overlay) Modal.Host = null; };
        ShowLogin();
    }

    void SetCard(string title, string sub, UIElement body)
    {
        var logo = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(16), Background = new ImageBrush(new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Assets/app.png"))) };
        var col = K.Col(0, logo.Center().M(0, 0, 0, 14), K.T(title, 24, P.Fg, FontWeights.ExtraBold).Center(), K.Muted(sub, 13.5, true).Center().M(0, 6, 0, 22), body);
        ((TextBlock)col.Children[2]).TextAlignment = TextAlignment.Center;
        var box = K.Tile(col, 24, new Thickness(28, 28, 28, 24));
        card.Child = box.Enter(0, 200);
    }

    // ---------------------------------------------------------------- 로그인

    void ShowLogin()
    {
        mfaToken = null;
        var email = K.Input("example@email.com", AppSettings.Current.LastEmail ?? "");
        var (pg, pw) = K.Password("비밀번호");
        var auto = new CheckBox { Content = K.T("자동 로그인", 14), IsChecked = AppSettings.Current.AutoLogin };
        var err = K.T("", 13, P.Destructive, wrap: true);
        Clickable? btn = null;
        async Task Login()
        {
            err.Text = "";
            if (email.Text.Trim() == "" || pw.Password == "") { err.Text = "아이디(이메일)와 비밀번호를 입력해 주세요."; return; }
            btn!.IsEnabled = false;
            try
            {
                var r = await ApiClient.Instance.Login(email.Text.Trim(), pw.Password);
                AppSettings.Current.LastEmail = email.Text.Trim();
                AppSettings.Current.AutoLogin = auto.IsChecked == true;
                AppSettings.Current.Save();
                await Done(r);
            }
            catch (ApiException e) { err.Text = e.Message; }
            finally { btn.IsEnabled = true; }
        }
        email.KeyDown += (_, e) => { if (e.Key == Key.Enter) pw.Focus(); };
        pw.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = Login(); };
        btn = K.Button("로그인", () => _ = Login(), height: 46, fontSize: 15);
        var kakao = K.Press(K.Row(8, K.T("💬", 16), K.T("카카오로 로그인", 15, Palette.C("#191919"), FontWeights.SemiBold)).Center(), () => _ = KakaoLogin(), Palette.C("#FEE500"), radius: 12);
        kakao.Height = 46;
        kakao.Visibility = Visibility.Collapsed;
        _ = Task.Run(Kakao.EnabledAsync).ContinueWith(t => { if (t.Result) kakao.Visibility = Visibility.Visible; }, TaskScheduler.FromCurrentSynchronizationContext());
        var links = K.Row(4,
            K.Press(K.T("회원가입", 13.5, P.MutedFg, FontWeights.Medium), ShowSignup, radius: 6, padding: new Thickness(8, 4, 8, 4)),
            K.T("·", 13, P.MutedFg),
            K.Press(K.T("비밀번호 찾기", 13.5, P.MutedFg, FontWeights.Medium), ShowFind, radius: 6, padding: new Thickness(8, 4, 8, 4))).Center();
        SetCard("공유 캘린더", "아이디(이메일)와 비밀번호로 로그인하세요.", K.Col(12,
            K.Col(6, K.Label("아이디 (이메일)"), email), K.Col(6, K.Label("비밀번호"), pg), auto, err, btn, kakao, links));
        Loaded += (_, _) => { if (email.Text == "") email.Focus(); else pw.Focus(); };
    }

    async Task KakaoLogin()
    {
        var res = await Kakao.OpenAsync(Kakao.StartUrl, this);
        if (res?.GetValueOrDefault("kakao_ticket") is { Length: > 0 } ticket)
        {
            try
            {
                var r = await ApiClient.Instance.SendAsync<LoginResult>(HttpMethod.Post, "/auth/kakao/exchange", new { ticket });
                await Done(r);
            }
            catch (ApiException e) { await Dialogs.Alert("카카오 로그인", e.Message); }
            return;
        }
        var msg = Kakao.Message(res);
        if (msg != null) await Dialogs.Alert("카카오 로그인", msg);
    }

    async Task Done(LoginResult r)
    {
        if (r.MfaRequired) { mfaToken = r.MfaToken; ShowMfa(); return; }
        await Session.CompleteLoginAsync(r);
        Succeeded = true;
        Close();
    }

    void ShowMfa()
    {
        var recovery = false;
        var code = K.Input("6자리 코드");
        var err = K.T("", 13, P.Destructive, wrap: true);
        var hint = K.Muted("OTP 앱(Google OTP 등)의 6자리 코드를 입력하세요.", 13.5, true);
        Clickable? toggle = null;
        async Task Confirm()
        {
            var c = code.Text.Trim().Replace(" ", "");
            if (c == "") { err.Text = "코드를 입력해 주세요."; return; }
            try { await Done(await ApiClient.Instance.LoginMfa(mfaToken!, c)); }
            catch (ApiException e)
            {
                if (e.Code is "MFA_EXPIRED" or "TOO_MANY_ATTEMPTS") { await Dialogs.Alert("2단계 인증", e.Message); ShowLogin(); return; }
                err.Text = e.Message;
            }
        }
        code.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = Confirm(); };
        toggle = K.Press(K.T("복구 코드 사용", 13.5, P.Primary, FontWeights.Medium), () =>
        {
            recovery = !recovery;
            code.Tag = recovery ? "복구 코드" : "6자리 코드";
            hint.Text = recovery ? "저장해 둔 복구 코드 하나를 입력하세요." : "OTP 앱(Google OTP 등)의 6자리 코드를 입력하세요.";
            ((TextBlock)toggle!.Child).Text = recovery ? "OTP 코드 사용" : "복구 코드 사용";
        }, radius: 6, padding: new Thickness(8, 4, 8, 4));
        SetCard("2단계 인증", "로그인을 마치려면 한 번 더 확인합니다.", K.Col(12, hint, code, err,
            K.Button("확인", () => _ = Confirm(), height: 46, fontSize: 15),
            K.Row(4, toggle, K.T("·", 13, P.MutedFg), K.Press(K.T("처음으로", 13.5, P.MutedFg, FontWeights.Medium), ShowLogin, radius: 6, padding: new Thickness(8, 4, 8, 4))).Center()));
        code.Focus();
    }

    // ---------------------------------------------------------------- 이메일 인증 (회원가입 · 비밀번호 찾기 공용)

    /// <summary>이메일 → 인증코드 → verificationToken</summary>
    UIElement EmailVerify(string purpose, Action<string, string> verified)
    {
        var email = K.Input("example@email.com");
        var code = K.Input("인증코드 6자리");
        var err = K.T("", 13, P.Destructive, wrap: true);
        var info = K.Muted("", 13, true);
        var codeRow = K.Col(6, K.Label("인증코드"), K.Line(null, code, K.Button("인증하기", () => _ = Verify(), "default", height: 40).M(8, 0, 0, 0)));
        codeRow.Visibility = Visibility.Collapsed;
        async Task Send()
        {
            err.Text = "";
            try
            {
                await ApiClient.Instance.PostJ("/auth/code/request", new { email = email.Text.Trim(), purpose });
                info.Text = "인증코드를 보냈습니다. 메일함(스팸함 포함)을 확인해 주세요.";
                codeRow.Visibility = Visibility.Visible;
                code.Focus();
            }
            catch (ApiException e) { err.Text = e.Message; }
        }
        async Task Verify()
        {
            err.Text = "";
            try
            {
                var r = await ApiClient.Instance.PostJ("/auth/code/verify", new { email = email.Text.Trim(), purpose, code = code.Text.Trim() });
                verified(email.Text.Trim(), r.GetProperty("verificationToken").GetString()!);
            }
            catch (ApiException e) { err.Text = e.Message; }
        }
        code.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = Verify(); };
        email.KeyDown += (_, e) => { if (e.Key == Key.Enter) _ = Send(); };
        return K.Col(12, K.Col(6, K.Label("이메일"), K.Line(null, email, K.Button("코드 받기", () => _ = Send(), "pastel", height: 40).M(8, 0, 0, 0))), info, codeRow, err);
    }

    UIElement Back() => K.Press(K.T("로그인으로 돌아가기", 13.5, P.MutedFg, FontWeights.Medium), ShowLogin, radius: 6, padding: new Thickness(8, 4, 8, 4)).Center();

    void ShowSignup()
    {
        SetCard("회원가입", "이메일 인증 후 가입 신청하면, 관리자 승인 후 사용할 수 있습니다.", K.Col(14, EmailVerify("signup", (email, token) =>
        {
            var name = K.Input("이름", maxLength: 30);
            var (p1g, p1) = K.Password("영문+숫자 8자 이상");
            var (p2g, p2) = K.Password("비밀번호 재입력");
            var err = K.T("", 13, P.Destructive, wrap: true);
            async Task Submit()
            {
                if (name.Text.Trim() == "") { err.Text = "이름을 입력해 주세요."; return; }
                if (p1.Password != p2.Password) { err.Text = "비밀번호가 일치하지 않습니다."; return; }
                try
                {
                    await ApiClient.Instance.PostJ("/auth/signup", new { email, verificationToken = token, name = name.Text.Trim(), password = p1.Password });
                    await Dialogs.Alert("가입 신청 완료", "관리자가 승인하면 로그인할 수 있습니다.");
                    AppSettings.Current.LastEmail = email;
                    ShowLogin();
                }
                catch (ApiException e) { err.Text = e.Message; }
            }
            SetCard("회원가입", email, K.Col(12, K.Col(6, K.Label("이름"), name), K.Col(6, K.Label("비밀번호"), p1g), K.Col(6, K.Label("비밀번호 확인"), p2g), err,
                K.Button("가입 신청", () => _ = Submit(), height: 46, fontSize: 15), Back()));
        }), Back()));
    }

    void ShowFind()
    {
        SetCard("비밀번호 찾기", "가입한 이메일(관리자는 관리자 메일)로 인증코드를 받아 비밀번호를 재설정합니다.", K.Col(14, EmailVerify("reset", (email, token) =>
        {
            var (p1g, p1) = K.Password("영문+숫자 8자 이상");
            var (p2g, p2) = K.Password("비밀번호 재입력");
            var err = K.T("", 13, P.Destructive, wrap: true);
            async Task Submit()
            {
                if (p1.Password != p2.Password) { err.Text = "비밀번호가 일치하지 않습니다."; return; }
                try
                {
                    await ApiClient.Instance.PostJ("/auth/password/reset", new { email, verificationToken = token, password = p1.Password });
                    await Dialogs.Alert("비밀번호 변경", "새 비밀번호로 로그인해 주세요.");
                    AppSettings.Current.LastEmail = email;
                    ShowLogin();
                }
                catch (ApiException e) { err.Text = e.Message; }
            }
            SetCard("비밀번호 변경", email, K.Col(12, K.Col(6, K.Label("새 비밀번호"), p1g), K.Col(6, K.Label("새 비밀번호 확인"), p2g), err,
                K.Button("비밀번호 변경", () => _ = Submit(), height: 46, fontSize: 15), Back()));
        }), Back()));
    }
}
