using Forms = System.Windows.Forms;
using System.Windows.Input;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using System.Windows;
using System.Windows.Controls;

using TelvioIPTV.Interop;
using TelvioIPTV.Models;
using TelvioIPTV.Services;
namespace TelvioIPTV;
public partial class MainWindow : Window
{
    private readonly MpvPlayer _player = new();

    private readonly Forms.Panel _videoPanel = new() {
        Dock = Forms.DockStyle.Fill, BackColor = System.Drawing.Color.Black,
        // Route clicks over the native mpv child to the enabled parent.
        Enabled = false
    };
    private System.Windows.IInputElement? _previousFocus;
    private double _minWidth, _minHeight;
    private Thickness _rootMargin, _bodyMargin, _playerMargin;

    private sealed class VideoSurface : Forms.Panel
    {
        public VideoSurface() => SetStyle(Forms.ControlStyles.StandardClick |
            Forms.ControlStyles.StandardDoubleClick | Forms.ControlStyles.Selectable, true);
        public Func<bool>? EscapePressed { get; set; }
        public Action<Forms.Keys>? Arrow {get;set;}
        protected override bool ProcessCmdKey(ref Forms.Message msg, Forms.Keys keyData)
        {
            if(keyData is Forms.Keys.Left or Forms.Keys.Right or Forms.Keys.Up or Forms.Keys.Down) { Arrow?.Invoke(keyData); return true; }
            return (keyData == Forms.Keys.Escape && EscapePressed?.Invoke() == true)
                || base.ProcessCmdKey(ref msg, keyData);
        }
    }
    private List<Channel> _allChannels = new();
    private bool _fullscreen;
    private WindowState _oldState; private WindowStyle _oldStyle; private ResizeMode _oldResize;
    public MainWindow()
    {
        InitializeComponent();
        try { _store = PlaylistStore.Read(); }
        catch { _locked = true; }
        SourceInitialized += (_,_) => ApplyCaption(this);
        Activated += (_,_) => ApplyCaption(this);
        ContentRendered += (_,_) => ApplyCaption(this);
        InitTracks(); InitNetwork();
        var surface = new VideoSurface { Dock = Forms.DockStyle.Fill, EscapePressed = ExitFullscreen, Arrow=HandleArrow };
        surface.Controls.Add(_videoPanel);
        VideoHost.Child = surface; Install(surface);
        PreviewKeyDown += (_, e) => {
            if (e.Key == System.Windows.Input.Key.Escape && ExitFullscreen()) e.Handled = true;
        };
        Closing += (_,_)=>{ HideOverlay(); _pip?.Close(); };
        Loaded += async (_,_) => { try { _player.Initialize(_videoPanel.Handle); _player.SetVolume((int)_volume); StatusText.Text = T("Видео движок тайёр. MPV ишга тушди."); } catch (Exception ex) { StatusText.Text = T("Видео движок: ") + ex.Message; return; } await StartAsync(); };
        Closed += (_,_) => { _clock.Stop(); _loading.Cancel(); _player.Dispose(); };
    }
    private int _volume=80;
    private void HandleArrow(Forms.Keys key)
    {
        switch(key) {
            case Forms.Keys.Left: Step(-1); break;
            case Forms.Keys.Right: Step(1); break;
            case Forms.Keys.Up: AdjustVolume(120); break;
            case Forms.Keys.Down: AdjustVolume(-120); break;
        }
    }
    private void Pause_Click(object s,RoutedEventArgs e){ _player.TogglePause(); Reveal(); }
    private void Forward(object s,RoutedEventArgs e)=>Jump(30);
    private void Audio_Click(object s,RoutedEventArgs e)=>OpenTracks(s,false);
    private void Subtitle_Click(object s,RoutedEventArgs e)=>OpenTracks(s,true);
    private void Fullscreen_Click(object s, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (ExitFullscreen()) return;
        HideOverlay(); _fullscreen = true; ResizePlayer();
        _panes = (ChannelsPane.Visibility, GuidePane.Visibility);
        _previousFocus = System.Windows.Input.Keyboard.FocusedElement;
        (_oldState, _oldStyle, _oldResize) = (WindowState, WindowStyle, ResizeMode);
        (_minWidth, _minHeight) = (MinWidth, MinHeight);
        (_rootMargin, _bodyMargin, _playerMargin) =
            (RootLayout.Margin, BodyLayout.Margin, PlayerLayout.Margin);
        WindowState = WindowState.Normal;
        MinWidth = MinHeight = 0;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        HeaderBar.Visibility = ChannelsPane.Visibility = GuidePane.Visibility =
            PlaybackBar.Visibility = StatusText.Visibility = Visibility.Collapsed;
        RootLayout.Margin = BodyLayout.Margin = PlayerLayout.Margin = new Thickness(0);
        Grid.SetRow(BodyLayout, 0);
        Grid.SetRowSpan(BodyLayout, 2);
        Grid.SetColumn(PlayerLayout, 0);
        Grid.SetColumnSpan(PlayerLayout, 3);
        WindowState = WindowState.Maximized;
        StartEdge();
        VideoHost.Child?.Focus();
        Reveal();
    }

    private bool ExitFullscreen()
    {
        if (!_fullscreen) return false;
        _fullscreen = false;
        StopEdge();
        HideOverlay(); RestoreCursor();
        WindowState = WindowState.Normal;
        WindowStyle = _oldStyle;
        ResizeMode = _oldResize;
        MinWidth = _minWidth;
        MinHeight = _minHeight;
        Grid.SetRowSpan(BodyLayout, 1);
        Grid.SetRow(BodyLayout, 1);
        Grid.SetColumnSpan(PlayerLayout, 1);
        Grid.SetColumn(PlayerLayout, 1);
        RootLayout.Margin = _rootMargin;
        BodyLayout.Margin = _bodyMargin;
        PlayerLayout.Margin = _playerMargin;
        HeaderBar.Visibility = PlaybackBar.Visibility = StatusText.Visibility = Visibility.Visible;
        (ChannelsPane.Visibility, GuidePane.Visibility) = _panes; ResizePlayer();
        WindowState = _oldState;
        if (_previousFocus != null) System.Windows.Input.Keyboard.Focus(_previousFocus);
        _previousFocus = null;
        return true;
    }
    private (Visibility, Visibility) _panes;
    private PlaylistStore _store = new();
    private PlaylistProfile? Profile => _store.Profiles.ElementAtOrDefault(_store.Active);
    private CancellationTokenSource _loading = new();
    private readonly System.Windows.Threading.DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(10) };
    private Channel? _current;
    private Programme? _archive;
    private DateTime _day = DateTime.Today;
    private Dictionary<string,List<Programme>> _guide = new(StringComparer.OrdinalIgnoreCase);
    private List<Programme> Schedule => _current == null ? new() :
        _guide.GetValueOrDefault(_current.TvgId) ?? _guide.GetValueOrDefault(_current.TvgName)
        ?? _guide.GetValueOrDefault(_current.Name) ?? new();
    private record GroupRow(string Label, string Icon, int Count, List<Channel> Items);
    private List<Channel> _view = new();
    private bool _locked;
    private async Task StartAsync()
    {
        PreviewKeyDown += Shortcut;
        _clock.Tick += async (_,_) => { UpdateInfo(); if(DateTime.UtcNow>=_checkAt) await FetchGuide(); };
        _clock.Start();
        if (_locked) { StatusText.Text = T("Сақланган маълумотларни очиб бўлмади. Ёзиш тўхтатилди."); return; }
        InitPreferences(); ApplyTheme(); ChannelsPane.Width = Math.Clamp(_store.Sidebar,200,460);
        await Activate();
        if (!_store.PlaylistPromptShown && _store.Profiles.Count==0) {
            Manage(this,new RoutedEventArgs());
            _store.PlaylistPromptShown=true;
            Persist();
        }
    }
    private void Persist()
    {
        if (_locked) return;
        try { _store.Save(); }
        catch { System.Windows.MessageBox.Show(T("Созламаларни сақлаб бўлмади.")); }
    }
    private void SettingsClick(object sender,RoutedEventArgs e) => ShowPanel(true);
    private void Manage(object sender,RoutedEventArgs e) => ShowPanel(false);
    private void ShowPanel(bool settings)
    {
        if (_locked) return;
        RestoreCursor(); _idle.Stop(); _poll.Stop(); HideOverlay();
        RootLayout.IsHitTestVisible = false; KeyboardNavigation.SetTabNavigation(Editor,KeyboardNavigationMode.Cycle);
        VideoHost.Visibility = Visibility.Hidden;
        SettingsPane.Visibility=settings?Visibility.Visible:Visibility.Collapsed;
        PlaylistPane.Visibility=settings?Visibility.Collapsed:Visibility.Visible;
        Editor.Visibility = Visibility.Visible;
        if(settings){ Locales.Focus(); return; }
        PlaylistHeading.Text=T(_store.Profiles.Count==0?"Плейлист қўшинг":"Плейлистлар");
        Profiles.ItemsSource = null;
        Profiles.ItemsSource = _store.Profiles;
        Profiles.SelectedItem = Profile;
        Fill(Profile); TitleBox.Focus();
    }
    private void Fill(PlaylistProfile? p)
    {
        SaveBtn.Content = p == null ? T("Қўшиш") : T("Сақлаш");
        TitleBox.Text = p?.Name ?? "";
        SourceBox.Text = p?.Source ?? "";
        GuideBox.Text = p?.Guide ?? "";
        ErrorText.Text = "";
    }
    private async void SwitchProfile(object s,RoutedEventArgs e)
    {
        if (Profiles.SelectedIndex < 0) return;
        _store.Active = Profiles.SelectedIndex; Persist(); CancelEdit(s,e); await Activate();
    }
    private void EditProfile(object s, SelectionChangedEventArgs e) => Fill(Profiles.SelectedItem as PlaylistProfile);
    private void NewProfile(object s,RoutedEventArgs e) { Profiles.SelectedIndex = -1; Fill(null); TitleBox.Focus(); }
    private void CancelEdit(object s,RoutedEventArgs e)
    {
        Editor.Visibility = Visibility.Collapsed;
        RootLayout.IsHitTestVisible = true;
        VideoHost.Visibility = Visibility.Visible;
        SourceBox.Clear(); GuideBox.Clear();
    }
    private static void Browse(TextBox box,string filter)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = filter };
        if (dlg.ShowDialog() == true) box.Text = dlg.FileName;
    }
    private void BrowseList(object s,RoutedEventArgs e) => Browse(SourceBox,"M3U|*.m3u;*.m3u8");
    private void BrowseGuide(object s,RoutedEventArgs e) => Browse(GuideBox,"XMLTV|*.xml;*.gz");
    private void AddGuide(object s,RoutedEventArgs e) { Manage(s,e); GuideBox.Focus(); }
    private async void SaveProfile(object s,RoutedEventArgs e)
    {
        var source = SourceBox.Text.Trim();
        var name = TitleBox.Text.Trim();
        var guideSource = GuideBox.Text.Trim();
        if (source.Length == 0) { ErrorText.Text = T("Плейлист манзилини киритинг."); return; }
        var p = Profiles.SelectedItem as PlaylistProfile ?? new PlaylistProfile();
        if (p.Source != "" && p.Source != source)
        {
            var choice = System.Windows.MessageBox.Show(T("Янги плейлист сифатида сақлансинми?\nҲа — янги қўшиш. Йўқ — танланганини алмаштириш."),
                T("Плейлист"),MessageBoxButton.YesNoCancel);
            if (choice == MessageBoxResult.Cancel) return;
            if (choice == MessageBoxResult.Yes) p = new PlaylistProfile();
        }
        SaveBtn.IsEnabled = false; Editor.IsHitTestVisible = false; Keyboard.ClearFocus();
        ErrorText.Text = T("Юкланмоқда…");
        List<Channel> items;
        try {
            items = await Task.Run(() => M3uParser.ParseAsync(source));
            if (items.Count == 0) throw new InvalidOperationException();
        }
        catch { ErrorText.Text = T("Плейлист очилмади. Манзилни текширинг."); return; }
        finally { SaveBtn.IsEnabled = true; Editor.IsHitTestVisible = true; }
        if (!IsLoaded) return;
        if (!_store.Profiles.Contains(p)) _store.Profiles.Add(p);
        _store.Active = _store.Profiles.IndexOf(p);
        p.Name = name.Length == 0 ? $"IPTV {_store.Active+1}" : name;
        p.Source = source; p.Guide = guideSource;
        Persist(); CancelEdit(s,e); await Activate(items);
    }
    private async void RemoveProfile(object s,RoutedEventArgs e)
    {
        if (Profiles.SelectedItem is not PlaylistProfile p ||
            System.Windows.MessageBox.Show(T("Плейлист ўчирилсинми?"),p.Name,MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        var keep = Profile;
        _store.Profiles.Remove(p);
        _store.Active = keep == null ? 0 : Math.Max(0,_store.Profiles.IndexOf(keep));
        Persist(); CancelEdit(s,e); await Activate();
    }
    private async Task Activate(List<Channel>? items = null)
    {
        _loading.Cancel(); _loading = new();
        var token = _loading.Token;
        _idle.Stop(); _poll.Stop(); _click.Stop(); HideOverlay(); _pip?.Close(); RestoreCursor();  _mainNet=null; _player.Stop(); _current = null; ClearTracks(); _archive = null; Logo.Source = null;
        _minute = -1; _guide.Clear(); _allChannels = new(); _view = new();
        ChannelList.ItemsSource = null; SearchBox.Clear(); ShowGroups();
        _day = DateTime.Today; DrawDays(); UpdateInfo(true);
        Account.Content = Profile?.Name ?? T("＋ Плейлист");
        if (Profile is not {} p) { StatusText.Text = T("Плейлист қўшинг"); return; }
        StatusText.Text = T("Юкланмоқда…");
        try {
            var list = items ?? await Task.Run(() => M3uParser.ParseAsync(p.Source,token),token);
            if (token.IsCancellationRequested) return;
            _allChannels = list;
            var oldIds = new Dictionary<string,string>();
            foreach (var c in list)
            {
                string old = $"{c.TvgId}|Other|{c.Name}";
                oldIds.TryAdd(old,Id(c));
                if (p.Stars.Remove(old)) p.Stars.Add(Id(c));
                c.IsFavorite = p.Stars.Contains(Id(c));
            }
            p.Recent = p.Recent.Select(key=>oldIds.GetValueOrDefault(key,key)).ToList();
            ShowGroups();
            StatusText.Text = $"{list.Count} "+T("канал");
            var last = list.FirstOrDefault(c => Id(c) == p.Recent.FirstOrDefault());
            if (last != null) Play(last);
            if (list.Count>0 && !_store.NetworkShown && !Editor.IsVisible) {
                ShowPanel(true);
                SmartSwitch.Focus();
                _store.NetworkShown=true;
                Persist();
            }
        }
        catch { if (!token.IsCancellationRequested) StatusText.Text = T("Плейлист юкланмади. Плейлистни текширинг."); return; }
        await FetchGuide(initial:true);
    }
    private static string Id(Channel c) => $"{c.TvgId}|{c.Group}|{c.Name}";
    private void ShowGroups()
    {
        var recent = Profile?.Recent ?? new List<string>();
        var rows = new List<GroupRow>();
        void Add(string label,string icon,List<Channel> items) => rows.Add(new(label,icon,items.Count,items));
        Add(T("Барча каналлар"),"▦",_allChannels);
        Add(T("Севимлилар"),"★",_allChannels.Where(c=>c.IsFavorite).ToList());
        Add(T("Охирги кўрилган"),"◷",_allChannels.Where(c=>recent.Contains(Id(c))).OrderBy(c=>recent.IndexOf(Id(c))).ToList());
        int number = 0;
        foreach (var g in _allChannels.GroupBy(c=>c.Group,StringComparer.OrdinalIgnoreCase))
        {
            number++;
            string label = System.Text.RegularExpressions.Regex.IsMatch(g.Key,@"^\d+[.)]") ? g.Key : $"{number}. {g.Key}";
            Add(label.Replace("Гуруҳсиз",T("Гуруҳсиз")),"▣",g.ToList());
        }
        Categories.ItemsSource = rows;
        Categories.Visibility = Visibility.Visible;
        ChannelList.Visibility = Visibility.Collapsed;
        CategoryTitle.Content = T("Категориялар")+$"    {_allChannels.Count}   ⌃";
        GroupHint.Visibility = _allChannels.Count > 0 && _allChannels.All(c=>c.Group == "Гуруҳсиз")
            ? Visibility.Visible : Visibility.Collapsed;
    }
    private bool IsGroupLink => _current!=null && StatusText.Text==_current.Group;
    private void GroupHover(object sender,System.Windows.Input.MouseEventArgs e)
        => StatusText.Cursor=IsGroupLink ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.Arrow;
    private void OpenGroup(object sender,MouseButtonEventArgs e)
    {
        if(!IsGroupLink || _current==null)return;
        SearchBox.Clear();
        ChannelsPane.Visibility=Visibility.Visible;
        CurrentFolder();
        e.Handled=true;
    }
    private void CurrentFolder()
    {
        if(_current==null)return;
        var folder=_current.Group;
        var rows=_allChannels.Where(c=>string.Equals(c.Group,folder,StringComparison.OrdinalIgnoreCase)).ToList();
        if(rows.Count>0)ShowChannels(folder.Replace("Гуруҳсиз",T("Гуруҳсиз")),rows);
    }
    private void BackClick(object s,RoutedEventArgs e)
    {
        if (Categories.IsVisible && _view.Count > 0) { ShowChannels(_label,_view); return; }
        SearchBox.Clear(); ShowGroups();
    }
    private string _label = "";
    private void PickCategory(object s,RoutedEventArgs e)
    {
        if (s is Button { DataContext: GroupRow row }) ShowChannels(row.Label,row.Items);
    }
    private bool _sync;
    private void ShowChannels(string label,List<Channel> items)
    {
        _label = label; _view = items; GroupHint.Visibility = Visibility.Collapsed;
        Categories.Visibility = Visibility.Collapsed;
        ChannelList.Visibility = Visibility.Visible;
        CategoryTitle.Content = $"‹  {label}    ({items.Count})";
        _sync = true;
        ChannelList.ItemsSource = items;
        ChannelList.SelectedItem = _current;
        _sync = false;
        if (ChannelList.SelectedItem != null) ChannelList.ScrollIntoView(ChannelList.SelectedItem);
        else if (items.Count > 0) ChannelList.ScrollIntoView(items[0]);
        ResizePlayer();
    }
    private void PickChannel(object s,SelectionChangedEventArgs e)
    {
        if (!_sync && ChannelList.SelectedItem is Channel c) Play(c);
    }
    private void SearchChanged(object s,TextChangedEventArgs e)
    {
        if (!IsLoaded) return;
        string q = SearchBox.Text.Trim();
        Hint.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (q.Length == 0) { ShowGroups(); return; }
        ChannelsPane.Visibility = Visibility.Visible;
        ShowChannels(T("Натижалар"),_allChannels.Where(c=>c.Name.Contains(q,StringComparison.OrdinalIgnoreCase)).ToList());
    }
    private void Shortcut(object s,KeyEventArgs e)
    {
        if (e.Handled) return;
        if (Editor.IsVisible) {
            if (e.Key == Key.Escape && SaveBtn.IsEnabled) CancelEdit(s,e);
            return;
        }
        if (Keyboard.Modifiers==ModifierKeys.None && !SearchBox.IsKeyboardFocused &&
            e.Key is Key.Left or Key.Right or Key.Up or Key.Down) {
            HandleArrow((Forms.Keys)KeyInterop.VirtualKeyFromKey(e.Key)); e.Handled=true; return;
        }
        if(_fullscreen)return;
        if (e.Key == Key.OemQuestion && !SearchBox.IsKeyboardFocused) { SearchBox.Focus(); e.Handled = true; }
        else if (e.Key == Key.Escape) { SearchBox.Clear(); ShowGroups(); }
        else if (e.Key == Key.Space && !SearchBox.IsKeyboardFocused && Keyboard.FocusedElement is not Button) { _player.TogglePause(); Reveal(); e.Handled = true; }
    }
    private void ResizeSidebar(object s,System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        => ChannelsPane.Width = Math.Clamp(ChannelsPane.Width + e.HorizontalChange,200,460);
    private void SaveSidebar(object s,System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    { _store.Sidebar = ChannelsPane.Width; Persist(); }
    private void ChangeTheme(object s,RoutedEventArgs e)
    { _store.Light = !_store.Light; ApplyTheme(); Persist(); }
    private void ApplyTheme()
    {
        string[] keys = {"CanvasBrush","PanelBrush","TileBrush","Ink","Muted","Highlight","Accent","Field"};
        string[] palette = _store.Light
            ? new[]{"#F0F2F6","#FFFFFF","#E1E6EE","#161C2A","#455370","#F0DDF9","#66148C","#F4F6FA"}
            : new[]{"#101015","#19191F","#27272F","#F4F4F8","#ABB0C3","#412153","#DCABFF","#101017"};
        for(int i=0;i<keys.Length;i++)
            Resources[keys[i]] = new System.Windows.Media.BrushConverter().ConvertFromString(palette[i]);
        ApplyCaption(this);
        ApplyPipTheme();
        ThemeButton.Content = _store.Light ? T("☾  Қора мавзу") : T("☀  Оқ мавзу");
    }
    private void MenuClick(object s,RoutedEventArgs e) {
        ChannelsPane.Visibility = ChannelsPane.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        ResizePlayer();
    }
    private void GuideClick(object s,RoutedEventArgs e) {
        GuidePane.Visibility = GuidePane.IsVisible ? Visibility.Collapsed : Visibility.Visible;
        ResizePlayer();
    }
    private void FitVideo(object s,SizeChangedEventArgs e) => ResizePlayer();
    private void ResizePlayer()
    {
        if (PlayerLayout == null) return;
        PlayerLayout.MaxWidth = _fullscreen || GuidePane.Visibility == Visibility.Visible
            ? double.PositiveInfinity : Math.Max(480,(BodyLayout.ActualHeight - PlaybackBar.ActualHeight - 22)*16/9);
    }
    private void Play(Channel c, Programme? archive = null, DateTimeOffset? target=null)
    {
        string? url=c.Url;
        if(archive!=null) {
            var at=target??archive.Start;
            url=Archive.Link(c,at,archive.Stop,DateTimeOffset.Now);
            if(url==null) { StatusText.Text=T(T("Архив мавжуд эмас"));return; }
            _origin=at;
        }
        try { _player.Play(url); }
        catch { StatusText.Text = T("Канал очилмади"); return; }
        _mainNet=new Link(_player,url,archive==null);
        _mainNet.Configure(_store.SmartBuffer);
        RetryTag.Visibility=Visibility.Collapsed;
        RateTag.Text="↓ — Mbps"; BufferTag.Text=T("Буфер")+" —";
        _current = c; _archive = archive; StartTracks();
        SetLogo(c); RouteAudio();
        if (Profile is {} p) {
            p.Recent.Remove(Id(c)); p.Recent.Insert(0,Id(c));
            p.Recent = p.Recent.Take(50).ToList(); Persist();
        }
        StatusText.Text = archive == null ? c.Group : T("Архив");
        UpdateInfo(true); Reveal();
        if (Categories.IsVisible) ShowGroups();
    }
    private void SetLogo(Channel c)
    {
        Logo.Source = null;
        try { if (c.SafeLogo != null) Logo.Source = new System.Windows.Media.Imaging.BitmapImage(c.SafeLogo); } catch { }
    }
    private void Step(int direction)
    {
        var items = _view.Count > 0 ? _view : _allChannels;
        if (items.Count == 0) return;
        int i = _current == null ? -1 : items.IndexOf(_current);
        var c = items[i < 0 ? (direction > 0 ? 0 : items.Count-1) : (i+direction+items.Count)%items.Count];
        Play(c);
        if (ChannelList.Visibility==Visibility.Visible) ShowChannels(_label,items);
    }
    private void Previous(object s,RoutedEventArgs e) => Step(-1);
    private void Next(object s,RoutedEventArgs e) => Step(1);
    private int _sound = 80;
    private void Mute(object s,RoutedEventArgs e) {
        if (_volume > 0) { _sound = _volume; _volume = 0; }
        else _volume = _sound;
        ApplyVolume();
    }
    private void Live(object s,RoutedEventArgs e) { if (_current != null) Play(_current); }
    private void Restart(object s,RoutedEventArgs e) {
        if (_current != null && (_archive ?? Schedule.FirstOrDefault(x=>x.IsCurrent)) is {} show) Play(_current,show);
        else StatusText.Text = T("Дастур маълумоти йўқ");
    }
    private void Favorite(object s,RoutedEventArgs e) {
        if (_current is not {} c || Profile is not {} p) return;
        c.IsFavorite = !c.IsFavorite;
        if (c.IsFavorite) p.Stars.Add(Id(c)); else p.Stars.Remove(Id(c));
        Persist();
        if (Categories.IsVisible) ShowGroups();
        else if (_label == T("Севимлилар")) ShowChannels(_label,_allChannels.Where(x=>x.IsFavorite).ToList());
        else { _sync = true; ChannelList.Items.Refresh(); _sync = false; }
        UpdateInfo();
    }
    private void DrawDays()
    {
        Days.Children.Clear();
        string[] names = _lang=="ru" ? "Вс Пн Вт Ср Чт Пт Сб".Split() : _lang=="en" ? "Su Mo Tu We Th Fr Sa".Split() : "Як Ду Се Чо Па Жу Ша".Split();
        for (int i=-3;i<=3;i++) {
            var date = _day.AddDays(i);
            var b = new Button { Content = $"{names[(int)date.DayOfWeek]}\n{date:dd}", Padding = new Thickness(2,6,2,6) };
            if (i == 0) { b.Background = System.Windows.Media.Brushes.White; b.Foreground = System.Windows.Media.Brushes.Black; }
            b.Click += (_,_) => { _day = date; DrawDays(); UpdateInfo(true); };
            Days.Children.Add(b);
        }
    }
    private void PickShow(object s,SelectionChangedEventArgs e)
    {
        if (_sync || EpgList.SelectedItem is not Programme show || _current == null) return;
        EpgList.SelectedIndex = -1;
        if (show.Start <= DateTimeOffset.Now) Play(_current,show);
        else StatusText.Text = show.Description.Length > 0 ? show.Description : show.Title;
    }
    private static double Percent(Programme? p) => p == null ? 0 :
        Math.Clamp(100*(DateTimeOffset.Now-p.Start).TotalSeconds/(p.Stop-p.Start).TotalSeconds,0,100);
    private DateTime _lastGuideDay;
    private Programme? _now;
    private int _minute = -1;
    private void UpdateInfo(bool refresh = false)
    {
        var now = DateTime.Now;
        Clock.Text = now.ToString("HH:mm");
        var schedule = Schedule;
        var live = schedule.FirstOrDefault(x=>x.IsCurrent);
        if (_minute != now.Minute || refresh) {
            _minute = now.Minute;
            foreach (var c in _allChannels) {
                var shows = _guide.GetValueOrDefault(c.TvgId) ?? _guide.GetValueOrDefault(c.TvgName) ?? _guide.GetValueOrDefault(c.Name);
                var show = shows?.FirstOrDefault(x=>x.IsCurrent);
                c.OnAir = show?.Title ?? c.Group;
                c.Percent = Percent(show);
            }
            if (ChannelList.IsVisible) { _sync = true; ChannelList.Items.Refresh(); _sync = false; }
        }
        if (refresh || live != _now || _day != _lastGuideDay) {
            _lastGuideDay=_day; _now = live;
            _sync = true;
            var day = schedule.Where(x=>x.Start.LocalDateTime.Date == _day || (x.Start.LocalDateTime.Date < _day && x.Stop.LocalDateTime > _day)).ToList();
            foreach(var show in day)
                show.Replay=_current!=null && !show.IsCurrent && Archive.Available(_current,show.Start,DateTimeOffset.Now) ? "▶" : "";
            EpgList.ItemsSource = day;
            EpgDate.Text = _day.ToString("dddd, dd MMMM",new System.Globalization.CultureInfo(_lang=="uz"?"uz-Cyrl-UZ":_lang)) + (day.Count == 0 ? T("   ·   Дастур йўқ") : "");
            if (live != null && day.Contains(live)) EpgList.ScrollIntoView(live);
            _sync = false;
        }
        var p = _archive ?? live;
        NowChannel.Text = _current?.Name ?? "Telvio IPTV Player";
        NowProgramme.Text = p?.Title ?? _current?.Group ?? T("Канал танланмаган");
        bool favorite = _current?.IsFavorite == true;
        FullStar.Content = Star.Content = favorite ? "\uE735" : "\uE734";
        FullStar.ToolTip = Star.ToolTip = favorite ? T("★ Севимли") : T("☆ Севимли");
        var description = p == null ? "" : $"{p.Start.LocalDateTime:HH:mm} – {p.Stop.LocalDateTime:HH:mm}    {p.Description}";
        if (Details.Text != description) {
            Details.Text = description;
            DetailsScroll.ScrollToTop();
        }
        FullProgress.Value = Progress.Value = _archive==null ? Percent(live) : Math.Clamp(100*(Position()-_archive.Start).TotalSeconds/(_archive.Stop-_archive.Start).TotalSeconds,0,100);
    }
}
