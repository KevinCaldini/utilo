using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Utilo
{
    public abstract class Bindable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            Raise(name);
        }
        protected void Raise(params string[] names) { foreach (var n in names) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n)); }
        protected static Visibility Vis(bool b) => b ? Visibility.Visible : Visibility.Collapsed;
    }

    public enum ItemState { Idle, Closing, Stuck, Done, Failed }

    public sealed class LockVM : Bindable
    {
        public LockInfo Info { get; }
        public LockVM(LockInfo info) { Info = info; Icon = LoadIcon(info.ExePath); }

        public string Name => Info.Name;
        public ImageSource Icon { get; }
        public Visibility IconVisibility => Vis(Icon != null);
        public Visibility GlyphVisibility => Vis(Icon == null);

        // ícone de reserva, colorido pelo tipo
        public Geometry Glyph => Geometry.Parse(Info.Kind switch
        {
            LockKind.Service => "M10,6.5 A3.5,3.5 0 1 1 9.99,6.5 Z M10,1.5 V4 M10,16 V18.5 M1.5,10 H4 M16,10 H18.5 M4,4 L5.8,5.8 M14.2,14.2 L16,16 M4,16 L5.8,14.2 M14.2,5.8 L16,4",
            LockKind.System => "M10,1.8 L17,4.6 V9.6 C17,13.8 14,16.9 10,18.2 C6,16.9 3,13.8 3,9.6 V4.6 Z",
            LockKind.Explorer => "M2,5.5 C2,4.7 2.7,4 3.5,4 H7.6 L9.4,5.8 H16.5 C17.3,5.8 18,6.5 18,7.3 V15 C18,15.8 17.3,16.5 16.5,16.5 H3.5 C2.7,16.5 2,15.8 2,15 Z",
            LockKind.Console => "M2.5,4 H17.5 V16 H2.5 Z M5.5,8 L8,10 L5.5,12 M9.5,12.5 H13.5",
            _ => "M2.5,4 H17.5 V16 H2.5 Z M2.5,7 H17.5"
        });
        public Brush GlyphBrush => Info.Kind switch
        {
            LockKind.Service => Brushes_.Purple,
            LockKind.System => Brushes_.Gray,
            LockKind.Explorer => Brushes_.Yellow,
            LockKind.Console => Brushes_.Green,
            _ => Brushes_.Accent
        };

        public string Detail
        {
            get
            {
                if (_state == ItemState.Closing) return "Fechando...";
                if (_state == ItemState.Stuck) return Info.Kind == LockKind.App ? "Não fechou. Pode estar perguntando se quer salvar." : "Não respondeu.";
                if (_state == ItemState.Failed) return _error ?? "Não consegui fechar.";
                if (_state == ItemState.Done) return "Fechado";
                string what = Info.Kind switch
                {
                    LockKind.Service => "Serviço" + (Info.Service != null ? " · " + Info.Service : ""),
                    LockKind.System => "Processo do sistema",
                    LockKind.Explorer => "explorer.exe",
                    _ => Info.ExeName ?? ("PID " + Info.Pid)
                };
                if (Info.Files.Count == 1) what += " · " + Path.GetFileName(Info.Files[0]);
                else if (Info.Files.Count > 1) what += $" · {Info.Files.Count} arquivos";
                return what;
            }
        }
        public string DetailTooltip => Info.Files.Count > 0 ? string.Join("\n", Info.Files.Take(20)) : (Info.ExePath ?? Info.Name);
        public Brush DetailBrush => _state switch
        {
            ItemState.Stuck or ItemState.Failed => Brushes_.Orange,
            ItemState.Done => Brushes_.Green,
            _ => Brushes_.Dim
        };

        ItemState _state;
        string _error;
        public ItemState State
        {
            get => _state;
            set { _state = value; Raise(nameof(State), nameof(Detail), nameof(DetailBrush), nameof(ActionText), nameof(ActionVisibility), nameof(ActionEnabled), nameof(IsDanger), nameof(ShowVisibility)); }
        }
        public string Error { set { _error = value; Raise(nameof(Detail)); } }

        public bool CanAct => Info.Kind != LockKind.System;
        public string ActionText => _state == ItemState.Stuck ? "Forçar" : Info.Kind switch
        {
            LockKind.Explorer => "Reiniciar",
            LockKind.Service => "Parar",
            LockKind.App => "Fechar",
            _ => "Encerrar"
        };
        public bool IsDanger => _state == ItemState.Stuck;
        public Visibility ActionVisibility => Vis(CanAct && _state != ItemState.Done);
        public bool ActionEnabled => _state != ItemState.Closing;
        // quando ele não fecha sozinho, um botão para trazer a janela dele para frente
        public Visibility ShowVisibility => Vis(_state == ItemState.Stuck && Info.Kind == LockKind.App);

        static ImageSource LoadIcon(string exe)
        {
            if (exe == null || !File.Exists(exe)) return null;
            try
            {
                using var ic = System.Drawing.Icon.ExtractAssociatedIcon(exe);
                if (ic == null) return null;
                var src = Imaging.CreateBitmapSourceFromHIcon(ic.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            catch { return null; }
        }
    }

    public static class Brushes_
    {
        static SolidColorBrush B(uint c) { var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return b; }
        public static readonly SolidColorBrush Accent = B(0x4CC2FF);
        public static readonly SolidColorBrush Purple = B(0xB59CFF);
        public static readonly SolidColorBrush Gray = B(0x9C9C9C);
        public static readonly SolidColorBrush Yellow = B(0xFFC83D);
        public static readonly SolidColorBrush Green = B(0x6CCB5F);
        public static readonly SolidColorBrush Orange = B(0xFFB04C);
        public static readonly SolidColorBrush Teal = B(0x4FD1C5);
        public static readonly SolidColorBrush Pink = B(0xF28BB4);
        public static readonly SolidColorBrush Mint = B(0x6EE7B7);
        public static readonly SolidColorBrush Dim = B(0xA8A8A8);
    }

    public sealed class FlyoutVM : Bindable
    {
        public ObservableCollection<LockVM> Items { get; } = new();

        string _title = "Utilo", _subtitle = "";
        public string Title { get => _title; set { Set(ref _title, value); Raise(nameof(HeaderText)); } }
        public string Subtitle { get => _subtitle; set { Set(ref _subtitle, value); Raise(nameof(SubtitleVisibility)); } }
        public Visibility SubtitleVisibility => Vis(!string.IsNullOrEmpty(_subtitle) && _page == "main");

        public ObservableCollection<AddonVM> Addons { get; } = new();
        /// <summary>Os que têm tela própria ficam em cima, antes do "Quem está usando?".</summary>
        public ObservableCollection<AddonVM> TopAddons { get; } = new();
        public ObservableCollection<AddonVM> OtherAddons { get; } = new();

        bool _aviso = true;
        public bool AvisoEnabled { get => _aviso; set => Set(ref _aviso, value); }

        /// <summary>Junto do aviso "Arquivo em Uso" do Windows (mostra "Tentar de novo").</summary>
        public bool Attached { get; set; }

        // home | main | notes
        string _page = "home";
        public string Page
        {
            get => _page;
            set { _page = value; Raise(nameof(Page), nameof(MainVisibility), nameof(HomeVisibility), nameof(NotesVisibility), nameof(BackVisibility), nameof(IconVisibility), nameof(HeaderText), nameof(SubtitleVisibility), nameof(FooterVisibility), nameof(HomeFooterVisibility), nameof(SettingsVisibility), nameof(GearVisibility), nameof(RefreshVisibility), nameof(AdminButtonVisibility)); }
        }
        public Visibility MainVisibility => Vis(_page == "main");
        public Visibility HomeVisibility => Vis(_page == "home");
        public Visibility NotesVisibility => Vis(_page == "notes");
        public Visibility BackVisibility => Vis(_page == "notes" || _page == "settings");
        public Visibility IconVisibility => Vis(_page != "notes" && _page != "settings");
        public Visibility SettingsVisibility => Vis(_page == "settings");
        public Visibility GearVisibility => Vis(_page == "home");
        public Visibility HomeFooterVisibility => Vis(_page == "home");
        public string HeaderText => _page switch { "notes" => "Notas de atualização", "settings" => "Configurações", "home" => "Utilo", _ => _title };

        // empty (nada escolhido) | scanning | list | free | error
        string _state = "empty";
        public string State
        {
            get => _state;
            set { _state = value; Raise(nameof(State), nameof(ScanningVisibility), nameof(ListVisibility), nameof(FreeVisibility), nameof(ErrorVisibility), nameof(FooterVisibility), nameof(AdminHintVisibility), nameof(RefreshVisibility), nameof(AdminButtonVisibility), nameof(NoticeVisibility), nameof(RetryVisibility)); }
        }
        public Visibility ScanningVisibility => Vis(_state == "scanning");
        public Visibility ListVisibility => Vis(_state == "list");
        public Visibility FreeVisibility => Vis(_state == "free");
        public Visibility ErrorVisibility => Vis(_state == "error");

        string _error;
        public string ErrorText { get => _error; set => Set(ref _error, value); }

        string _notice;
        public string Notice { get => _notice; set { Set(ref _notice, value); Raise(nameof(NoticeVisibility)); } }
        public Visibility NoticeVisibility => Vis(!string.IsNullOrEmpty(_notice) && _state == "list");

        public Visibility AdminButtonVisibility => Vis(!App.IsElevated && _page == "main" && _state != "empty");
        public Visibility AdminHintVisibility => Vis(!App.IsElevated && _state == "free" && !Attached);
        public Visibility RetryVisibility => Vis(Attached && _state == "free");

        public int ClosableCount => Items.Count(i => i.CanAct && i.State != ItemState.Done);
        public Visibility FooterVisibility => Vis(_page == "main" && _state == "list" && ClosableCount > 1);
        public Visibility RefreshVisibility => Vis(_page == "main" && _state != "empty" && _state != "scanning");
        public void Changed() => Raise(nameof(FooterVisibility), nameof(ClosableCount), nameof(RefreshVisibility), nameof(NoticeVisibility));
    }

    public sealed class AddonVM : Bindable
    {
        public Addon Def { get; }
        public AddonVM(Addon def) { Def = def; }
        public string Title => Def.Title;
        public string Description => Def.Description;
        public Geometry Glyph => Geometry.Parse(Def.Glyph);
        public Brush GlyphBrush => Def.Color;
        public bool Opens => Def.Opens;
        public Visibility ChevronVisibility => Vis(Def.Opens);

        bool _enabled, _busy;
        string _status; bool _statusError;
        public bool Enabled { get => _enabled; set => Set(ref _enabled, value); }
        public bool Busy { get => _busy; set { Set(ref _busy, value); Raise(nameof(NotBusy)); } }
        public bool NotBusy => !_busy;
        public string Status { get => _status; set { Set(ref _status, value); Raise(nameof(StatusVisibility)); } }
        public bool StatusError { get => _statusError; set { Set(ref _statusError, value); Raise(nameof(StatusBrush)); } }
        public Brush StatusBrush => _statusError ? Brushes_.Orange : Brushes_.Dim;
        public Visibility StatusVisibility => Vis(!string.IsNullOrEmpty(_status));
    }
}
