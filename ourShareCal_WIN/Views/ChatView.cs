using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using ourShareCal_WIN.Core;
using ourShareCal_WIN.Ui;

namespace ourShareCal_WIN.Views;

/// <summary>대화 탭 (웹 ChatScreen.js): 대화방 목록 ↔ 대화방</summary>
public class ChatView : Border
{
    long? roomId;
    ChatRoomView? room;

    public ChatView()
    {
        ChatStore.Changed += () => { if (roomId == null && IsLoaded) RenderList(); };
        RenderList();
    }

    public void Activate()
    {
        ChatStore.OpenRoom(roomId);
        if (roomId == null) RenderList();
        if (!ChatStore.Loaded) _ = ChatStore.RefreshRooms();
    }

    public void Open(long id)
    {
        roomId = id;
        ChatStore.OpenRoom(id);
        room = new ChatRoomView(id, () => { roomId = null; room = null; ChatStore.OpenRoom(null); RenderList(); _ = ChatStore.RefreshRooms(); });
        Child = room.Enter(16);
    }

    void RenderList()
    {
        var p = ThemeManager.Current;
        var list = new StackPanel { Margin = new Thickness(10, 0, 10, 12) };
        if (!ChatStore.Loaded) list.Children.Add(K.Muted("불러오는 중…", 13).Center().M(0, 40, 0, 0));
        else if (ChatStore.Rooms.Count == 0) list.Children.Add(K.Col(8, K.I("MessageCircle", 32, p.MutedFg).Center(), K.Muted("아직 대화가 없습니다.", 14).Center()).M(0, 60, 0, 0));
        foreach (var r in ChatStore.Rooms) list.Children.Add(Row(r));
        var dock = new DockPanel();
        var head = K.Line(null, K.T("대화", 20, p.Fg, FontWeights.Bold), K.IconButton("SquarePen", NewChat, "새 1:1 대화", 36, 18));
        head.Margin = new Thickness(16, 6, 12, 8);
        DockPanel.SetDock(head, Dock.Top);
        dock.Children.Add(head);
        dock.Children.Add(K.Scroll(list));
        Child = dock;
    }

    FrameworkElement Row(ChatRoomInfo r)
    {
        var p = ThemeManager.Current;
        var avatar = r.IsGroup ? K2.Avatar(null, r.Name, 44, "Users", Palette.C(r.Color ?? "#A9C2F2")) : K2.Avatar(r.Peer?.AvatarUrl, r.Name, 44);
        var name = K.Row(6, K.T(r.Name ?? "", 15, p.Fg, FontWeights.SemiBold, maxLines: 1), r.IsGroup ? K.Muted(r.MemberCount.ToString(), 13) : null);
        var right = K.Col(4, K.Muted(r.Last != null ? ChatStore.ListTime(r.Last.CreatedAt) : "", 11.5), r.Unread > 0 ? K.Badge(r.Unread) : null);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        if (right.Children.Count > 1 && right.Children[1] is FrameworkElement b) b.HorizontalAlignment = HorizontalAlignment.Right;
        var line = K.Line(avatar.M(0, 0, 12, 0), K.Col(3, name, K.T(r.Last?.Preview ?? "대화를 시작해 보세요", 13, p.MutedFg, maxLines: 1)), right.M(8, 0, 0, 0));
        return K.Press(line, () => Open(r.Id), radius: 16, padding: new Thickness(10, 10, 10, 10));
    }

    /// <summary>1:1 대화 상대 고르기 (웹 ContactPicker)</summary>
    void NewChat()
    {
        var p = ThemeManager.Current;
        Modal? m = null;
        var list = new StackPanel();
        var filter = K.Input("이름 검색");
        List<ChatContact> all = [];
        void Render()
        {
            list.Children.Clear();
            var q = filter.Text.Trim();
            foreach (var c in all.Where(c => q == "" || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)))
                list.Children.Add(K.Press(K.Line(K2.Avatar(c.AvatarUrl, c.Name, 40).M(0, 0, 12, 0), K.Col(2, K.Semi(c.Name, 14.5), c.Email != null ? K.Muted(c.Email, 12) : null)),
                    async () =>
                    {
                        try { var id = await ChatStore.Direct(c.Id); m!.Close(); await ChatStore.RefreshRooms(); Open(id); }
                        catch (ApiException e) { Dialogs.Snack(e.Message); }
                    }, radius: 12, padding: new Thickness(10, 8, 10, 8)));
            if (list.Children.Count == 0) list.Children.Add(K.Muted(all.Count == 0 ? "같은 그룹 멤버가 없습니다." : "찾는 사람이 없습니다.", 13).M(4, 12, 0, 0));
        }
        filter.TextChanged += (_, _) => Render();
        var body = new DockPanel { Height = 440 };
        DockPanel.SetDock(filter, Dock.Top);
        body.Children.Add(filter);
        body.Children.Add(K.Scroll(list).M(0, 10, 0, 0));
        m = Modal.Show(Modal.Frame("새 대화", body, () => m!.Close(), subtitle: "같은 그룹 멤버와 1:1 대화", scroll: false), 420);
        _ = Load();
        async Task Load()
        {
            try { all = (await ChatStore.Contacts()).Contacts; Render(); }
            catch (ApiException e) { list.Children.Add(K.Muted(e.Message, 13)); }
        }
    }
}

/// <summary>
/// 대화방 (웹 ChatRoom.js): 위로 올리면 이전 메시지, 새 메시지는 실시간.
///   Enter 보내기 / Shift+Enter 줄바꿈, Ctrl+V 사진 붙여넣기, 파일 끌어다 놓기, 📎 파일 고르기, 사진 서랍
/// </summary>
public class ChatRoomView : DockPanel
{
    readonly long roomId;
    readonly ScrollViewer scroll;
    readonly StackPanel list = new() { Margin = new Thickness(12, 8, 12, 8) };
    readonly TextBox input;
    List<ChatMessage> messages = [];
    List<ChatMember> members = [];
    bool hasMore, loadingOlder;
    readonly Border newBelow;
    long readUpTo;

    static Palette P => ThemeManager.Current;

    public ChatRoomView(long roomId, Action back)
    {
        this.roomId = roomId;
        var p = P;
        var meta = ChatStore.Rooms.FirstOrDefault(r => r.Id == roomId);
        var avatar = meta is { IsGroup: true } ? K2.Avatar(null, meta.Name, 32, "Users", Palette.C(meta.Color ?? "#A9C2F2")) : K2.Avatar(meta?.Peer?.AvatarUrl, meta?.Name, 32);
        var head = K.Line(K.IconButton("ChevronLeft", back, "목록", 36, 20).M(0, 0, 4, 0),
            K.Row(10, avatar, K.Col(0, K.T(meta?.Name ?? "대화", 15, p.Fg, FontWeights.Bold, maxLines: 1), meta is { IsGroup: true } ? K.Muted($"{meta.MemberCount}명", 12) : null)),
            K.IconButton("Images", PhotoDrawer, "주고받은 사진", 36, 18));
        head.Margin = new Thickness(8, 2, 10, 6);
        SetDock(head, Dock.Top);
        Children.Add(head);

        input = K.Input("메시지 입력", multiline: true, maxLength: 4000);
        input.MinHeight = 40;
        input.MaxHeight = 140;
        input.FontSize = AppSettings.Current.ChatFont - 1;
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { e.Handled = true; _ = SendText(); }
            else if (e.Key == Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Clipboard.ContainsImage()) { e.Handled = true; _ = SendClipboardImage(); }
            else if (e.Key == Key.V && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Clipboard.ContainsFileDropList()) { e.Handled = true; _ = SendFiles(Clipboard.GetFileDropList().Cast<string>()); }
        };
        var composer = K.Line(K.IconButton("Paperclip", PickFiles, "파일 보내기", 38, 18).M(0, 0, 4, 0), input,
            K.IconButton("SendHorizontal", () => _ = SendText(), "보내기 (Enter)", 38, 18, p.Blue.Fg, p.Blue.Bg, 19).M(6, 0, 0, 0));
        composer.Margin = new Thickness(10, 6, 10, 12);
        SetDock(composer, Dock.Bottom);
        Children.Add(composer);

        scroll = K.Scroll(list);
        scroll.ScrollChanged += (_, e) =>
        {
            if (scroll.VerticalOffset < 40 && hasMore && !loadingOlder && messages.Count > 0) _ = LoadOlder();
            if (NearBottom) { newBelow!.Visibility = Visibility.Collapsed; MarkRead(); }
        };
        var area = new Grid();
        area.Children.Add(scroll);
        newBelow = K.Press(K.Row(6, K.I("ArrowDown", 14, p.PrimaryFg), K.T("새 메시지", 13, p.PrimaryFg, FontWeights.SemiBold)), () => scroll.ScrollToEnd(), p.Primary, radius: 16, padding: new Thickness(12, 6, 12, 6));
        newBelow.HorizontalAlignment = HorizontalAlignment.Center;
        newBelow.VerticalAlignment = VerticalAlignment.Bottom;
        newBelow.Margin = new Thickness(0, 0, 0, 8);
        newBelow.Visibility = Visibility.Collapsed;
        area.Children.Add(newBelow);
        area.AllowDrop = true;
        area.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) _ = SendFiles(files); };
        Children.Add(area);

        list.Children.Add(K.Muted("불러오는 중…", 13).Center().M(0, 40, 0, 0));
        ChatStore.Event += OnEvent;
        Unloaded += (_, _) => ChatStore.Event -= OnEvent;
        Loaded += (_, _) => { ChatStore.Event -= OnEvent; ChatStore.Event += OnEvent; input.Focus(); };
        _ = Load();
    }

    bool NearBottom => scroll.ScrollableHeight - scroll.VerticalOffset < 60;

    async Task Load()
    {
        try
        {
            var r = ChatStore.Room(roomId);
            var m = ChatStore.Messages(roomId);
            members = (await r).Members;
            var res = await m;
            messages = res.Messages;
            hasMore = res.HasMore;
            Render();
            await Dispatcher.InvokeAsync(() => scroll.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Loaded);
            MarkRead();
        }
        catch (ApiException e) { list.Children.Clear(); list.Children.Add(K.T(e.Message, 13, P.Destructive).Center().M(0, 40, 0, 0)); }
    }

    async Task LoadOlder()
    {
        loadingOlder = true;
        try
        {
            var res = await ChatStore.Messages(roomId, messages[0].Id);
            var prev = scroll.ExtentHeight;
            messages.InsertRange(0, res.Messages.Where(x => messages.All(y => y.Id != x.Id)));
            hasMore = res.HasMore;
            Render();
            scroll.UpdateLayout();
            scroll.ScrollToVerticalOffset(scroll.VerticalOffset + scroll.ExtentHeight - prev);
        }
        catch (ApiException) { }
        finally { loadingOlder = false; }
    }

    void OnEvent(ChatEvent evt)
    {
        if (evt.Type == "message" && evt.RoomId == roomId && evt.Message is { } m)
        {
            if (messages.Any(x => x.Id == m.Id)) return;
            var wasBottom = NearBottom || m.SenderId == Session.User?.Id;
            messages.Add(m);
            Render();
            if (wasBottom) Dispatcher.InvokeAsync(() => { scroll.ScrollToEnd(); MarkRead(); }, System.Windows.Threading.DispatcherPriority.Loaded);
            else newBelow.Visibility = Visibility.Visible;
        }
        else if (evt.Type == "read" && evt.RoomId == roomId)
        {
            var mem = members.FirstOrDefault(x => x.Id == evt.UserId);
            if (mem != null && evt.LastId > mem.LastReadId) { mem.LastReadId = evt.LastId; Render(); }
        }
    }

    void MarkRead()
    {
        var last = messages.LastOrDefault();
        if (last == null || last.Id <= readUpTo || !ChatStore.Visible) return;
        readUpTo = last.Id;
        _ = ChatStore.MarkRead(roomId, last.Id);
    }

    void Render()
    {
        var p = P;
        var me = Session.User?.Id;
        list.Children.Clear();
        if (hasMore) list.Children.Add(K.Muted("위로 올리면 이전 메시지", 11.5).Center().M(0, 0, 0, 8));
        if (messages.Count == 0) list.Children.Add(K.Muted("첫 메시지를 보내 보세요.", 13).Center().M(0, 40, 0, 0));
        string? lastDay = null;
        for (int i = 0; i < messages.Count; i++)
        {
            var m = messages[i];
            var dk = ChatStore.Local(m.CreatedAt).ToString("yyyyMMdd");
            if (dk != lastDay)
            {
                var sep = new Grid();
                sep.ColumnDefinitions.Add(new ColumnDefinition());
                sep.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                sep.ColumnDefinitions.Add(new ColumnDefinition());
                var l1 = new Border { Height = 1, Background = Palette.B(p.Border), VerticalAlignment = VerticalAlignment.Center };
                var l2 = new Border { Height = 1, Background = Palette.B(p.Border), VerticalAlignment = VerticalAlignment.Center };
                var lbl = K.Muted(ChatStore.DayLabel(m.CreatedAt), 12).M(12, 0, 12, 0);
                Grid.SetColumn(lbl, 1);
                Grid.SetColumn(l2, 2);
                sep.Children.Add(l1); sep.Children.Add(lbl); sep.Children.Add(l2);
                list.Children.Add(sep.M(0, 12, 0, 12));
                lastDay = dk;
            }
            var prev = i > 0 ? messages[i - 1] : null;
            var next = i < messages.Count - 1 ? messages[i + 1] : null;
            string Min(ChatMessage x) => ChatStore.Local(x.CreatedAt).ToString("yyyyMMddHHmm");
            var head = prev == null || prev.SenderId != m.SenderId || Min(prev) != Min(m) || ChatStore.Local(prev.CreatedAt).Date != ChatStore.Local(m.CreatedAt).Date;
            var tail = next == null || next.SenderId != m.SenderId || Min(next) != Min(m);
            var unread = members.Count(x => x.Id != m.SenderId && x.LastReadId < m.Id);
            list.Children.Add(Bubble(m, m.SenderId == me, head, tail, unread));
        }
    }

    FrameworkElement Bubble(ChatMessage m, bool mine, bool head, bool tail, int unread)
    {
        var p = P;
        var fs = AppSettings.Current.ChatFont;
        UIElement content;
        if (m.Kind == "image")
        {
            var (w, h) = Fit(m.File?.Width ?? 240, m.File?.Height ?? 180);
            var img = Img.Cover(null, w, h, 14, async () => Img.FromBytes(await ChatStore.FileBytes(m.Id), 600));
            img.Cursor = Cursors.Hand;
            img.MouseLeftButtonUp += (_, _) => OpenImage(m);
            img.ContextMenu = Menu(m);
            content = img;
        }
        else if (m.Kind == "file")
        {
            var f = K.Press(K.Line(K.Box(K.I("FileText", 20, p.Primary).Center(), p.Blue.Bg, 10).M(0, 0, 10, 0),
                K.Col(1, K.T(m.File?.Name ?? "파일", 14, p.Fg, FontWeights.SemiBold, maxLines: 1), K.Muted(ChatStore.FormatBytes(m.File?.Size ?? 0), 12)),
                K.I("Download", 16, p.MutedFg).M(10, 0, 0, 0)), () => _ = Save(m), mine ? p.Tile : p.Muted, radius: 16, padding: new Thickness(12, 10, 12, 10));
            f.BorderBrush = Palette.B(p.Border);
            f.BorderThickness = new Thickness(1);
            f.MaxWidth = 280;
            if (((DockPanel)f.Child).Children[0] is Border ib) { ib.Width = ib.Height = 36; }
            content = f;
        }
        else
        {
            var t = new TextBox
            {
                Text = m.Text,
                FontSize = fs,
                FontFamily = K.Font,
                Foreground = Palette.B(mine ? p.Blue.Fg : p.Fg),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                IsReadOnly = true,
                TextWrapping = TextWrapping.Wrap,
                Padding = new Thickness(0),
                Style = null,
            };
            t.Template = TextOnlyTemplate;
            content = new Border
            {
                Child = t,
                Background = Palette.B(mine ? p.Blue.Bg : p.Muted),
                CornerRadius = mine ? new CornerRadius(18, head ? 6 : 18, 18, 18) : new CornerRadius(head ? 6 : 18, 18, 18, 18),
                Padding = new Thickness(12, 8, 12, 8),
            };
        }
        var meta = K.Col(0, unread > 0 ? K.T(unread.ToString(), 11, p.Primary, FontWeights.SemiBold) : null, tail ? K.T(ChatStore.ClockTime(m.CreatedAt), 11, p.MutedFg) : null);
        meta.VerticalAlignment = VerticalAlignment.Bottom;
        meta.Margin = new Thickness(6, 0, 6, 0);
        if (mine) foreach (var c in meta.Children.OfType<FrameworkElement>()) c.HorizontalAlignment = HorizontalAlignment.Right;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        if (content is FrameworkElement ce) ce.MaxWidth = Math.Max(160, (ActualWidth > 0 ? ActualWidth : 400) * 0.72);
        if (mine) { row.Children.Add(meta); row.Children.Add(content); }
        else { row.Children.Add(content); row.Children.Add(meta); }
        if (mine) return row.M(0, head ? 6 : 2, 0, 0);
        var col = K.Col(4, head ? K.T(m.SenderName, 12.5, p.MutedFg, FontWeights.Medium) : null, row);
        var avatar = head ? K2.Avatar(m.SenderAvatar, m.SenderName, 32) : (FrameworkElement)new Border { Width = 32 };
        avatar.VerticalAlignment = VerticalAlignment.Top;
        return K.Row(8, avatar, col).M(0, head ? 8 : 2, 0, 0);
    }

    static readonly ControlTemplate TextOnlyTemplate = MakeTemplate();
    static ControlTemplate MakeTemplate()
    {
        var t = new ControlTemplate(typeof(TextBox));
        var host = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };
        host.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        host.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        t.VisualTree = host;
        return t;
    }

    static (double, double) Fit(int w, int h)
    {
        double max = 240;
        var s = Math.Min(max / Math.Max(1, w), max / Math.Max(1, h));
        s = Math.Min(s, 1);
        return (Math.Max(80, w * s), Math.Max(60, h * s));
    }

    ContextMenu Menu(ChatMessage m)
    {
        var cm = new ContextMenu();
        var save = new MenuItem { Header = "저장" };
        save.Click += (_, _) => _ = Save(m);
        cm.Items.Add(save);
        return cm;
    }

    void OpenImage(ChatMessage m)
    {
        var imgs = messages.Where(x => x.Kind == "image").ToList();
        PhotoViewer.Show(imgs.Select(x => (Func<Task<BitmapSource?>>)(async () => Img.FromBytes(await ChatStore.FileBytes(x.Id)))).ToList(), imgs.FindIndex(x => x.Id == m.Id), i => Save(imgs[i]));
    }

    static async Task Save(ChatMessage m)
    {
        var name = m.File?.Name ?? "파일";
        var dlg = new SaveFileDialog { FileName = name, Filter = "모든 파일|*.*" };
        if (dlg.ShowDialog() != true) return;
        try { await File.WriteAllBytesAsync(dlg.FileName, await ChatStore.FileBytes(m.Id)); Dialogs.Snack("저장했습니다."); }
        catch (Exception e) { Dialogs.Snack(e is ApiException a ? a.Message : "저장하지 못했습니다."); }
    }

    async Task SendText()
    {
        var text = input.Text.Trim();
        if (text == "") return;
        input.Text = "";
        try
        {
            var m = await ChatStore.SendText(roomId, text);
            if (m != null && messages.All(x => x.Id != m.Id)) { messages.Add(m); Render(); scroll.ScrollToEnd(); }
        }
        catch (ApiException e) { input.Text = text; Dialogs.Snack(e.Message); }
    }

    void PickFiles()
    {
        var dlg = new OpenFileDialog { Multiselect = true, Filter = "모든 파일|*.*" };
        if (dlg.ShowDialog() == true) _ = SendFiles(dlg.FileNames);
    }

    async Task SendFiles(IEnumerable<string> files)
    {
        var all = files.Take(10).ToList();
        int done = 0;
        foreach (var f in all)
        {
            if (new FileInfo(f).Length > ChatStore.MaxBytes) { Dialogs.Snack($"{Path.GetFileName(f)}: 파일은 20MB까지 보낼 수 있습니다."); continue; }
            Dialogs.Snack($"보내는 중… ({++done}/{all.Count})");
            try
            {
                var m = await ChatStore.SendFile(roomId, f);
                if (m != null && messages.All(x => x.Id != m.Id)) { messages.Add(m); Render(); scroll.ScrollToEnd(); }
            }
            catch (Exception e) { Dialogs.Snack(e is ApiException a ? a.Message : "파일을 보내지 못했습니다."); }
        }
    }

    async Task SendClipboardImage()
    {
        var img = Clipboard.GetImage();
        if (img == null) return;
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(img));
        using var ms = new MemoryStream();
        enc.Save(ms);
        if (!await Dialogs.Confirm("사진 보내기", "붙여 넣은 사진을 보낼까요?", "보내기")) return;
        try
        {
            var m = await ChatStore.SendBytes(roomId, ms.ToArray(), $"image-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            if (m != null && messages.All(x => x.Id != m.Id)) { messages.Add(m); Render(); scroll.ScrollToEnd(); }
        }
        catch (ApiException e) { Dialogs.Snack(e.Message); }
    }

    /// <summary>주고받은 사진 서랍 (GET /chat/rooms/:id/media)</summary>
    void PhotoDrawer()
    {
        Modal? md = null;
        var wrap = new WrapPanel();
        List<ChatMessage> items = [];
        bool more = false;
        Clickable moreBtn = null!;
        moreBtn = K.Button("더 보기", () => _ = Load(), "muted", height: 36);
        async Task Load()
        {
            try
            {
                var r = await ChatStore.Media(roomId, items.LastOrDefault()?.Id);
                more = r.HasMore;
                foreach (var it in r.Items)
                {
                    items.Add(it);
                    var idx = items.Count - 1;
                    if (it.Kind != "image") continue;
                    var c = Img.Cover(null, 110, 110, 10, async () => Img.FromBytes(await ChatStore.FileBytes(it.Id), 240));
                    c.Margin = new Thickness(0, 0, 6, 6);
                    c.Cursor = Cursors.Hand;
                    c.MouseLeftButtonUp += (_, _) =>
                    {
                        var imgs = items.Where(x => x.Kind == "image").ToList();
                        PhotoViewer.Show(imgs.Select(x => (Func<Task<BitmapSource?>>)(async () => Img.FromBytes(await ChatStore.FileBytes(x.Id)))).ToList(), imgs.FindIndex(x => x.Id == it.Id), i => Save(imgs[i]));
                    };
                    wrap.Children.Add(c);
                }
                moreBtn.Visibility = more ? Visibility.Visible : Visibility.Collapsed;
                if (items.Count == 0) wrap.Children.Add(K.Muted("주고받은 사진이 없습니다.", 13));
            }
            catch (ApiException e) { Dialogs.Snack(e.Message); }
        }
        md = Modal.Show(Modal.Frame("사진", K.Col(8, wrap, moreBtn), () => md!.Close()), 520);
        _ = Load();
    }
}
