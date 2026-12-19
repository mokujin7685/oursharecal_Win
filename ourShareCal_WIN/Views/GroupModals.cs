using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>그룹 만들기 · 관리 (웹 GroupModals.js): 이름 · 색 · 멤버 · 초대 · 나가기/삭제</summary>
public static class GroupModals
{
    static Palette P => ThemeManager.Current;
    static readonly string[] Colors = EventSheet.GroupColors;

    static FrameworkElement ColorPicker(string selected, Action<string> pick)
    {
        var wrap = new WrapPanel();
        foreach (var c in Colors)
        {
            var on = string.Equals(c, selected, StringComparison.OrdinalIgnoreCase);
            var sw = K.Press(on ? K.I("Check", 14, Palette.ReadableOn(Palette.C(c)), 3).Center() : null, () => pick(c), Palette.C(c), radius: 15);
            sw.Width = sw.Height = 30;
            sw.Margin = new Thickness(0, 0, 8, 8);
            if (on) { sw.BorderBrush = Palette.B(P.Fg); sw.BorderThickness = new Thickness(2); }
            wrap.Children.Add(sw);
        }
        return wrap;
    }

    static async Task After(Action refresh)
    {
        await Session.RefreshMetaAsync();
        Session.NotifySettingsChanged();
        _ = ChatStore.RefreshRooms();
        refresh();
    }

    public static void Create(Action refresh)
    {
        Modal? m = null;
        var name = K.Input("예: 가족, 회사", maxLength: 30);
        var color = Colors[Random.Shared.Next(Colors.Length)];
        var picker = new ContentControl();
        void Pick(string c) { color = c; picker.Content = ColorPicker(color, Pick); }
        Pick(color);
        var err = K.T("", 13, P.Destructive);
        async Task Save()
        {
            if (name.Text.Trim() == "") { err.Text = "그룹 이름을 입력해 주세요."; return; }
            try { await ApiClient.Instance.PostJ("/groups", new { name = name.Text.Trim(), color }); m!.Close(); await After(refresh); Dialogs.Snack("그룹을 만들었습니다."); }
            catch (ApiException e) { err.Text = e.Message; }
        }
        m = Modal.Show(Modal.Frame("새 그룹", K.Col(12, K.Label("그룹 이름"), name, K.Label("색상"), picker, err), () => m!.Close(), K.Button("만들기", () => _ = Save())), 440);
        name.Loaded += (_, _) => name.Focus();
    }

    public static void Manage(Group g, Action refresh)
    {
        Modal? m = null;
        var host = new StackPanel();
        var color = g.Color ?? Colors[0];
        void Render()
        {
            host.Children.Clear();
            var name = K.Input("그룹 이름", g.Name, maxLength: 30);
            var picker = new ContentControl();
            void Pick(string c) { color = c; picker.Content = ColorPicker(color, Pick); _ = Patch(new { color = c }); }
            picker.Content = ColorPicker(color, Pick);
            if (g.IsOwner || g.IsPersonal)
            {
                host.Children.Add(K.Label("그룹 이름"));
                host.Children.Add(K.Line(null, name, K.Button("변경", () => _ = Patch(new { name = name.Text.Trim() }), "muted", height: 40).M(8, 0, 0, 0)).M(0, 0, 0, 14));
                host.Children.Add(K.Label("색상"));
                host.Children.Add(picker.M(0, 0, 0, 10));
            }
            if (!g.IsPersonal)
            {
                var members = new StackPanel();
                host.Children.Add(K.Line(null, K.T("멤버", 15, P.Fg, FontWeights.Bold), g.IsOwner ? K.Button("멤버 초대", Invite, "pastel", "UserPlus", 32, 13) : null).M(0, 6, 0, 8));
                host.Children.Add(members);
                _ = LoadMembers(members);
            }
            var danger = g.IsPersonal ? null : g.IsOwner
                ? K.Button("그룹 삭제", () => _ = Delete(), "dangerSoft", "Trash2")
                : K.Button("그룹 나가기", () => _ = Leave(), "dangerSoft", "LogOut");
            if (danger != null) host.Children.Add(danger.M(0, 18, 0, 0));
        }

        async Task LoadMembers(StackPanel list)
        {
            try
            {
                var r = await ApiClient.Instance.GetJ($"/groups/{g.Id}/members");
                var rows = new List<UIElement?>();
                foreach (var u in r.GetProperty("members").EnumerateArray())
                {
                    var role = u.TryGetProperty("role", out var ro) ? ro.GetString() : null;
                    var name = u.GetProperty("name").GetString();
                    rows.Add(new Border
                    {
                        Padding = new Thickness(14, 10, 14, 10),
                        Child = K.Line(K2.Avatar(u.TryGetProperty("avatarUrl", out var av) ? av.GetString() : null, name, 34).M(0, 0, 12, 0),
                            K.Col(1, K.Semi(name, 14), u.TryGetProperty("email", out var em) ? K.Muted(em.GetString(), 12) : null),
                            role == "owner" ? K.Box(K.T("소유자", 11.5, P.Blue.Fg, FontWeights.SemiBold), P.Blue.Bg, 8, new Thickness(8, 2, 8, 2)) : null),
                    });
                }
                if (g.IsOwner)
                {
                    var inv = await ApiClient.Instance.GetJ($"/groups/{g.Id}/invitations");
                    foreach (var i in inv.GetProperty("invitations").EnumerateArray())
                    {
                        var id = i.GetProperty("id").GetInt64();
                        rows.Add(new Border
                        {
                            Padding = new Thickness(14, 10, 10, 10),
                            Child = K.Line(K2.Avatar(null, i.GetProperty("name").GetString(), 34).M(0, 0, 12, 0),
                                K.Col(1, K.Semi(i.GetProperty("name").GetString(), 14), K.Muted("수락 대기 중", 12)),
                                K.Button("취소", () => _ = Dialogs.Run(async () => { await ApiClient.Instance.DeleteJ($"/groups/{g.Id}/invitations/{id}"); Render(); }), "ghost", null, 30, 12.5)),
                        });
                    }
                }
                list.Children.Clear();
                list.Children.Add(K.Group(rows.ToArray()));
            }
            catch (ApiException e) { list.Children.Clear(); list.Children.Add(K.Muted(e.Message, 13)); }
        }

        async Task Patch(object body)
        {
            try
            {
                var r = await ApiClient.Instance.PatchJ($"/groups/{g.Id}", body);
                if (r.TryGetProperty("group", out var gr)) { var ng = gr.Deserialize<Group>(Json.Options); if (ng != null) { g.Name = ng.Name; g.Color = ng.Color; } }
                await After(refresh);
                Dialogs.Snack("바꿨습니다.");
            }
            catch (ApiException e) { Dialogs.Snack(e.Message); }
        }

        void Invite()
        {
            Modal? im = null;
            var q = K.Input("이메일 또는 이름");
            var list = new StackPanel();
            var err = K.T("", 13, P.Destructive, wrap: true);
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            timer.Tick += async (_, _) =>
            {
                timer.Stop();
                list.Children.Clear();
                var text = q.Text.Trim();
                if (text.Length < 1 || text.Contains('@')) return;
                try
                {
                    var r = await ApiClient.Instance.GetJ($"/groups/{g.Id}/member-candidates?name={ApiClient.Esc(text)}");
                    foreach (var u in r.GetProperty("users").EnumerateArray())
                    {
                        var id = u.GetProperty("id").GetInt64();
                        var isMember = u.GetProperty("isMember").GetBoolean();
                        var isInvited = u.GetProperty("isInvited").GetBoolean();
                        list.Children.Add(K.Line(null, K.Col(1, K.Semi(u.GetProperty("name").GetString(), 14), K.Muted(u.GetProperty("email").GetString(), 12)),
                            isMember ? K.Muted("멤버", 12.5) : isInvited ? K.Muted("대기 중", 12.5) : K.Button("초대", () => _ = Send(new { userId = id }), "pastel", null, 30, 12.5)).M(4, 6, 4, 6));
                    }
                }
                catch (ApiException) { }
            };
            q.TextChanged += (_, _) => { timer.Stop(); timer.Start(); };
            async Task Send(object body)
            {
                try { await ApiClient.Instance.PostJ($"/groups/{g.Id}/invitations", body); im!.Close(); Render(); Dialogs.Snack("초대를 보냈습니다."); }
                catch (ApiException e) { err.Text = e.Message; }
            }
            im = Modal.Show(Modal.Frame("멤버 초대", K.Col(10, K.Muted("가입한 회원의 이메일을 입력하거나 이름으로 찾으세요. 상대가 수락하면 멤버가 됩니다.", 13, true), q, list, err),
                () => im!.Close(), K.Button("이메일로 초대", () => { if (q.Text.Contains('@')) _ = Send(new { email = q.Text.Trim() }); else err.Text = "이메일을 입력하거나 아래 목록에서 고르세요."; })), 440);
            q.Loaded += (_, _) => q.Focus();
        }

        async Task Delete()
        {
            if (!await Dialogs.Confirm("그룹 삭제", $"'{g.Name}' 그룹과 그룹의 모든 일정·사진·대화가 지워집니다. 삭제할까요?", "삭제", true)) return;
            await Dialogs.Run(async () => { await ApiClient.Instance.DeleteJ($"/groups/{g.Id}"); m!.Close(); await After(refresh); Nav.Changed(); });
        }

        async Task Leave()
        {
            if (!await Dialogs.Confirm("그룹 나가기", $"'{g.Name}' 그룹에서 나갈까요?", "나가기", true)) return;
            await Dialogs.Run(async () => { await ApiClient.Instance.DeleteJ($"/groups/{g.Id}/members/me"); m!.Close(); await After(refresh); Nav.Changed(); });
        }

        Render();
        m = Modal.Show(Modal.Frame(g.Name, host, () => m!.Close(), subtitle: g.IsPersonal ? "개인 캘린더" : $"멤버 {g.MemberCount}명"), 480);
    }
}
