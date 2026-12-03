using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AstraYao.Desktop
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            string[] ids = { "jiayin", "jiayin-xiaodou" };
            string[] names = { "耀嘉音", "耀嘉音与小豆" };
            Rect work = SystemParameters.WorkArea;
            for (int i = 0; i < ids.Length; i++)
            {
                // Each version can be closed and reopened independently by relaunching.
                bool created;
                var instance = new Mutex(false, @"Local\AstraYao.Desktop." + ids[i], out created);
                if (!created) { instance.Dispose(); continue; }
                var window = new PetWindow(ids[i], names[i]);
                window.Closed += delegate { instance.Dispose(); };
                double desired = work.Left + work.Width / 2 + (i == 0 ? -206 : 14);
                window.Left = Math.Max(work.Left, Math.Min(desired, work.Right - window.Width));
                window.Top = Math.Max(work.Top, work.Bottom - window.Height - 22);
                window.Show();
            }
            if (app.Windows.Count > 0) app.Run();
        }
    }

    internal sealed class PetWindow : Window
    {
        private const int Idle = 0, Right = 1, Leftward = 2, Wave = 3, Hover = 4;
        private const int Failed = 5, Waiting = 6, Counting = 7, Review = 8, Automatic = -1;
        private const int CellWidth = 192, CellHeight = 208;
        private static readonly int[] AutomaticRows = { Counting, Counting, Counting, Review, Review, Review, Idle };
        private static readonly int[][] NativeDelays = {
            new[] {1680,660,660,840,840,1920},
            new[] {120,120,120,120,120,120,120,220},
            new[] {120,120,120,120,120,120,120,220},
            new[] {140,140,140,280},
            new[] {140,140,140,140,280},
            new[] {140,140,140,140,140,140,140,240},
            new[] {150,150,150,150,150,260},
            new[] {120,120,120,120,120,220},
            new[] {150,150,150,150,150,280}
        };
        private static readonly string[] Names = {
            "待机", "向右跑", "向左跑", "挥手", "悬停", "叹气", "等待", "数手指", "托腮转眼"
        };
        private readonly BitmapSource[,] cells = new BitmapSource[11, 8];
        private readonly string hoverName;
        private readonly Image sprite = new Image();
        private readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render);
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private double due;
        private int mode = Automatic, autoIndex, row, col;
        private bool temporary, pressed, dragging;
        private Point pressScreen, pressWindow, lastScreen;

        internal PetWindow(string id, string name)
        {
            hoverName = id == "jiayin" ? "提裙谢幕" : "蹲下摸小豆";
            Title = name;
            Width = CellWidth; Height = CellHeight;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            UseLayoutRounding = true;
            RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.NearestNeighbor);
            LoadCells(id);
            AutomationProperties.SetAutomationId(sprite, id);
            AutomationProperties.SetName(sprite, name);
            Content = sprite;
            ContextMenu = BuildMenu();
            ContextMenuOpening += delegate { RefreshChecks(); };
            timer.Tick += delegate { Advance(); };
            Loaded += delegate { ResumeMode(); };
            Closed += delegate { timer.Stop(); };
            MouseEnter += delegate {
                if (mode == Automatic && !pressed && !ContextMenu.IsOpen) StartRow(Hover, true);
            };
            MouseLeftButtonDown += OnPress;
            MouseMove += OnMove;
            MouseLeftButtonUp += OnRelease;
            LostMouseCapture += delegate {
                if (pressed) { pressed = dragging = false; ResumeMode(); }
            };
            MouseLeave += delegate {
                if (mode == Idle && !temporary && !pressed) ResumeMode();
            };
        }

        private void LoadCells(string id)
        {
            BitmapSource atlas;
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(id + ".png"))
                atlas = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad).Frames[0];
            atlas.Freeze();
            for (int r = 0; r < 11; r++)
                for (int c = 0; c < (r < 9 ? NativeDelays[r].Length : 8); c++)
                {
                    var crop = new CroppedBitmap(atlas, new Int32Rect(c * CellWidth, r * CellHeight, CellWidth, CellHeight));
                    crop.Freeze();
                    cells[r, c] = crop;
                }
        }

        private ContextMenu BuildMenu()
        {
            var menu = new ContextMenu();
            foreach (int choice in new[] { Automatic, Counting, Review, Hover, Idle, Waiting, Failed })
            {
                var item = new MenuItem {
                    Header = choice == Automatic ? "自动播放" : ActionName(choice),
                    Tag = choice, IsCheckable = true
                };
                item.Click += delegate {
                    mode = (int)item.Tag;
                    autoIndex = 0;
                    ResumeMode();
                    RefreshChecks();
                };
                menu.Items.Add(item);
            }
            menu.Items.Add(new Separator());
            var close = new MenuItem { Header = "关闭这个浮窗" };
            close.Click += delegate { Close(); };
            menu.Items.Add(close);
            return menu;
        }

        private void RefreshChecks()
        {
            foreach (object entry in ContextMenu.Items)
            {
                var option = entry as MenuItem;
                if (option != null && option.Tag is int)
                    option.IsChecked = (int)option.Tag == mode;
            }
        }

        private void StartRow(int nextRow, bool isTemporary)
        {
            row = nextRow; col = 0; temporary = isTemporary;
            due = clock.Elapsed.TotalMilliseconds;
            PaintAndSchedule();
        }

        private void ResumeMode()
        {
            StartRow(mode == Automatic ? AutomaticRows[autoIndex] : mode, false);
        }

        private string ActionName(int state)
        {
            return state == Hover ? hoverName : Names[state];
        }

        private static double PlaybackSpeed(int state)
        {
            if (state == Hover) return 0.75;
            if (state == Counting || state == Review) return 0.5;
            return 1.0;
        }

        private void PaintAndSchedule()
        {
            timer.Stop();
            sprite.Source = cells[row, col];
            AutomationProperties.SetItemStatus(sprite, ActionName(row) + " " + (col + 1) + "/" + NativeDelays[row].Length);
            double duration = NativeDelays[row][col] / PlaybackSpeed(row);
            double now = clock.Elapsed.TotalMilliseconds;
            // Recover from a system pause without skipping a pose or rapidly replaying missed ticks.
            if (now - due > 40) due = now;
            due += duration;
            timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1, due - now));
            timer.Start();
        }

        private void Advance()
        {
            col++;
            if (col >= NativeDelays[row].Length)
            {
                if (temporary && !dragging) { ResumeMode(); return; }
                if (!temporary && mode == Automatic)
                {
                    autoIndex = (autoIndex + 1) % AutomaticRows.Length;
                    row = AutomaticRows[autoIndex];
                }
                col = 0;
            }
            PaintAndSchedule();
        }

        private Point ScreenPosition(MouseEventArgs e)
        {
            var pixels = PointToScreen(e.GetPosition(this));
            return PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(pixels);
        }

        private void OnPress(object sender, MouseButtonEventArgs e)
        {
            if (!CaptureMouse()) return;
            pressed = true;
            pressScreen = lastScreen = ScreenPosition(e);
            pressWindow = new Point(Left, Top);
            e.Handled = true;
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!pressed)
            {
                if (mode == Idle && !temporary && !ContextMenu.IsOpen)
                {
                    Point point = e.GetPosition(this);
                    double dx = point.X - Width/2, dy = point.Y - Height/2;
                    if (dx*dx + dy*dy < 12*12) { if (!timer.IsEnabled) ResumeMode(); return; }
                    int index = ((int)Math.Floor(Math.Atan2(dx, -dy) * 8 / Math.PI + 16.5)) % 16;
                    timer.Stop();
                    sprite.Source = cells[9 + index/8, index%8];
                    AutomationProperties.SetItemStatus(sprite, "注视");
                }
                return;
            }
            Point current = ScreenPosition(e);
            Vector offset = current - pressScreen;
            if (!dragging && Math.Abs(offset.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(offset.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            bool wasDragging = dragging;
            dragging = true;
            double dxStep = current.X - lastScreen.X;
            if (!wasDragging || Math.Abs(dxStep) >= 2)
            {
                int direction = dxStep < 0 ? Leftward : Right;
                if (!wasDragging || direction != row) StartRow(direction, true);
            }
            Left = pressWindow.X + offset.X;
            Top = pressWindow.Y + offset.Y;
            lastScreen = current;
        }

        private void OnRelease(object sender, MouseButtonEventArgs e)
        {
            if (!pressed) return;
            bool moved = dragging;
            pressed = dragging = false;
            ReleaseMouseCapture();
            if (moved) ResumeMode(); else StartRow(Wave, true);
            e.Handled = true;
        }
    }
}
