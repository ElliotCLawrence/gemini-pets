using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GeminiPets.Models;
using GeminiPets.Services;
using Microsoft.Win32;

namespace GeminiPets
{
    public partial class MainWindow : Window
    {
        private const int HotkeyId = 0x5045; // "PE"
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_WIN = 0x0008;
        private const uint VK_P = 0x50;
        private const int WM_HOTKEY = 0x0312;
        private const string StartupRegKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValueName = "GeminiPets";

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        private const uint MONITOR_DEFAULTTONULL = 0;
        private const uint MONITOR_DEFAULTTONEAREST = 2;

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private readonly UserSettings _settings;
        private readonly Random _rng = new Random();
        private readonly DispatcherTimer _animTimer;
        private readonly DispatcherTimer _clickTimer;
        private readonly DispatcherTimer _bubbleHideTimer;
        private readonly DispatcherTimer _readySettleTimer;
        private readonly DispatcherTimer _roamTickTimer;
        private readonly DispatcherTimer _roamScheduleTimer;

        private StateWatcherService? _watcher;
        private TrayIconManager? _tray;
        private HwndSource? _hwndSource;
        private LoadedPet? _activePet;

        private string _logicalState = "idle";
        private string _visualState = "idle";
        private int _frameIndex;
        private bool _isHovering;
        private bool _isDragging;
        private bool _isDraggingMini;
        private bool _isTuckedPeeked;
        private bool _roamingActive;
        private double _roamTargetLeft;
        private double _roamSpeedPerTick = 2.0;

        private POINT _dragStartCursor;
        private Point _grabOffsetDip;
        private DateTime _lastManualDropUtc = DateTime.MinValue;
        private double _savedUntuckedLeft;

        public MainWindow()
        {
            InitializeComponent();
            _settings = UserSettings.Load(AppPaths.SettingsFile);

            _animTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(220)
            };
            _animTimer.Tick += AnimTimer_Tick;

            _clickTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(230)
            };
            _clickTimer.Tick += SingleClickTimer_Tick;

            _bubbleHideTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromSeconds(4.5)
            };
            _bubbleHideTimer.Tick += (_, _) =>
            {
                _bubbleHideTimer.Stop();
                if (_visualState == "idle" && !_isHovering)
                {
                    SpeechBubble.Visibility = Visibility.Collapsed;
                }
            };

            _readySettleTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromSeconds(9)
            };
            _readySettleTimer.Tick += (_, _) =>
            {
                _readySettleTimer.Stop();
                if (_visualState == "ready")
                {
                    SetVisualState("idle");
                    UpdateStatusColors("ready"); // keep subtle green dot
                }
            };

            _roamTickTimer = new DispatcherTimer(DispatcherPriority.Render, Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(33)
            };
            _roamTickTimer.Tick += RoamTickTimer_Tick;

            _roamScheduleTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
            {
                Interval = TimeSpan.FromSeconds(14)
            };
            _roamScheduleTimer.Tick += RoamScheduleTimer_Tick;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadActivePet(_settings.ActivePetId);
            RestorePosition();
            ApplyModeVisuals();
            RefreshMenuLabels();
            RebuildSwitchPetPanel();

            RegisterGlobalHotkey();

            _tray = new TrayIconManager();
            _tray.OpenAntigravityRequested += TriggerAntigravityLaunch;
            _tray.OpenGeminiRequested += () => TriggerGeminiLaunch(true);
            _tray.WakePetRequested += WakePet;
            _tray.ToggleTuckRequested += ToggleTuck;
            _tray.ToggleMiniRequested += ToggleMiniMode;
            _tray.QuickPromptRequested += ToggleQuickPrompt;
            _tray.QuitRequested += QuitApp;

            _watcher = new StateWatcherService(AppPaths.StateDir, Dispatcher);
            _watcher.StateChanged += OnAgentStateChanged;
            _watcher.CommandReceived += OnPetCommandReceived;

            _animTimer.Start();
            _roamScheduleTimer.Start();

            ShowBubble($"Hi! I'm {_activePet?.Manifest.Name ?? "Cletus"}! *snort* 🫧", 5.0);
        }

        private void RegisterGlobalHotkey()
        {
            try
            {
                var helper = new WindowInteropHelper(this);
                _hwndSource = HwndSource.FromHwnd(helper.Handle);
                if (_hwndSource != null)
                {
                    _hwndSource.AddHook(WndProc);
                    RegisterHotKey(helper.Handle, HotkeyId, MOD_WIN | MOD_ALT, VK_P);
                }
            }
            catch
            {
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && wParam.ToInt32() == HotkeyId)
            {
                WakePet();
                ToggleQuickPrompt();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void LoadActivePet(string petId)
        {
            LoadedPet? pet = PetBundleLoader.LoadPet(AppPaths.PetsDir, petId);
            if (pet == null)
            {
                pet = PetBundleLoader.LoadPet(AppPaths.PetsDir, "cletus");
            }
            if (pet == null)
            {
                var available = PetBundleLoader.DiscoverPets(AppPaths.PetsDir);
                if (available.Count > 0)
                {
                    pet = PetBundleLoader.LoadPet(AppPaths.PetsDir, available[0].Id);
                }
            }
            if (pet == null) return;

            _activePet = pet;
            _settings.ActivePetId = pet.Manifest.Id;
            double scale = _settings.Scale > 0.5 ? _settings.Scale : pet.Manifest.DefaultScale;
            double pxW = Math.Clamp(pet.Manifest.FrameWidth * scale, 72, 168);
            double pxH = Math.Clamp(pet.Manifest.FrameHeight * scale, 72, 168);

            PetSpriteImage.Width = pxW;
            PetSpriteImage.Height = pxH;
            GroundShadow.Width = Math.Max(48, pxW * 0.68);
            MiniPetIcon.Source = pet.GetFrames("idle")[0];
            MenuPetTitle.Text = pet.Manifest.Name;

            _frameIndex = 0;
            RenderCurrentFrame();
            UpdateMiniLabel();
        }

        private Point PhysicalToDip(int x, int y)
        {
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                return source.CompositionTarget.TransformFromDevice.Transform(new Point(x, y));
            }
            return new Point(x, y);
        }

        private POINT DipToPhysical(double x, double y)
        {
            var source = PresentationSource.FromVisual(this);
            if (source?.CompositionTarget != null)
            {
                Point p = source.CompositionTarget.TransformToDevice.Transform(new Point(x, y));
                return new POINT { X = (int)Math.Round(p.X), Y = (int)Math.Round(p.Y) };
            }
            return new POINT { X = (int)Math.Round(x), Y = (int)Math.Round(y) };
        }

        private Rect GetWorkAreaDipAtPhysicalPoint(POINT pt)
        {
            IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
            if (hMon != IntPtr.Zero)
            {
                var mi = new MONITORINFO { cbSize = (uint)Marshal.SizeOf<MONITORINFO>() };
                if (GetMonitorInfo(hMon, ref mi))
                {
                    Point topLeft = PhysicalToDip(mi.rcWork.Left, mi.rcWork.Top);
                    Point bottomRight = PhysicalToDip(mi.rcWork.Right, mi.rcWork.Bottom);
                    return new Rect(topLeft, bottomRight);
                }
            }
            return SystemParameters.WorkArea;
        }

        private Rect GetCurrentWindowWorkAreaDip()
        {
            POINT centerPhys = DipToPhysical(Left + Width / 2.0, Top + Height - 64.0);
            return GetWorkAreaDipAtPhysicalPoint(centerPhys);
        }

        private static bool HasMonitorAtPhysicalPoint(int x, int y)
        {
            return MonitorFromPoint(new POINT { X = x, Y = y }, MONITOR_DEFAULTTONULL) != IntPtr.Zero;
        }

        private (double MarginX, double TopOffset) GetSpriteBoundsOffsets()
        {
            double spriteW = Math.Max(72, PetSpriteImage.Width);
            double spriteH = Math.Max(72, PetSpriteImage.Height);
            double spriteMarginX = (Width - spriteW) / 2.0;
            double spriteTopOffset = Height - spriteH - 8.0;
            return (spriteMarginX, spriteTopOffset);
        }

        private void RestorePosition()
        {
            if (_settings.Left.HasValue && _settings.Top.HasValue)
            {
                POINT savedCenterPhys = DipToPhysical(_settings.Left.Value + Width / 2.0, _settings.Top.Value + Height - 64.0);
                Rect wa = GetWorkAreaDipAtPhysicalPoint(savedCenterPhys);
                var (marginX, topOffset) = GetSpriteBoundsOffsets();
                Left = Clamp(wa.Left - marginX, wa.Right - Width + marginX, _settings.Left.Value);
                Top = Clamp(wa.Top - topOffset, wa.Bottom - Height + 24.0, _settings.Top.Value);
            }
            else
            {
                Rect wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 18;
                Top = wa.Bottom - Height + 4;
            }

            _savedUntuckedLeft = Left;
            if (_settings.IsTucked)
            {
                ApplyTuckedPosition(immediate: true);
            }
        }

        private static double Clamp(double min, double max, double value)
        {
            if (max < min) return min;
            return Math.Max(min, Math.Min(max, value));
        }

        private void ApplyModeVisuals()
        {
            if (_settings.IsMiniMode)
            {
                NormalPetView.Visibility = Visibility.Collapsed;
                MiniPillView.Visibility = Visibility.Visible;
                MenuMiniText.Text = "🐾  Expand to Full Pet";
                ActionMenuPopup.PlacementTarget = MiniPillView;
            }
            else
            {
                NormalPetView.Visibility = Visibility.Visible;
                MiniPillView.Visibility = Visibility.Collapsed;
                MenuMiniText.Text = "💊  Switch to Mini Pill Mode";
                ActionMenuPopup.PlacementTarget = PetHitBox;
            }
            UpdateMiniLabel();
        }

        private void SetVisualState(string state)
        {
            string normalized = (state ?? "idle").Trim().ToLowerInvariant();
            if (_visualState != normalized)
            {
                _visualState = normalized;
                _frameIndex = 0;
                RenderCurrentFrame();
            }

            int ms = _activePet?.GetFrameMs(_visualState) ?? 220;
            _animTimer.Interval = TimeSpan.FromMilliseconds(ms);
            UpdateStatusColors(_visualState);
            UpdateMiniLabel();

            if (_visualState != "idle")
            {
                StopRoaming();
            }
        }

        private void AnimTimer_Tick(object? sender, EventArgs e)
        {
            if (_activePet == null) return;
            var frames = _activePet.GetFrames(_visualState);
            _frameIndex = (_frameIndex + 1) % frames.Length;
            PetSpriteImage.Source = frames[_frameIndex];
        }

        private void RenderCurrentFrame()
        {
            if (_activePet == null) return;
            var frames = _activePet.GetFrames(_visualState);
            if (frames.Length == 0) return;
            PetSpriteImage.Source = frames[_frameIndex % frames.Length];
        }

        private void UpdateStatusColors(string state)
        {
            string hex = state switch
            {
                "thinking" => "#818CF8",
                "working" => "#38BDF8",
                "waiting" => "#FBBF24",
                "ready" => "#34D399",
                "error" => "#FB7185",
                _ => "#7EE8FA"
            };
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            StatusDot.Fill = brush;
            BadgeInnerDot.Fill = brush;
            MiniStatusDot.Fill = brush;
            StateIndicatorBadge.BorderBrush = brush;
        }

        private void UpdateMiniLabel()
        {
            string name = _activePet?.Manifest.Name ?? "Cletus";
            string label = _logicalState switch
            {
                "thinking" => "Thinking",
                "working" => "Working",
                "waiting" => "Waiting",
                "ready" => "Ready",
                "error" => "Error",
                _ => "Idle"
            };
            MiniLabel.Text = $"{name} • {label}";
            MenuPetState.Text = $"  •  {label}";
            _tray?.SetTooltip($"Gemini Pets — {name} ({label})");
        }

        private void ShowBubble(string text, double autoHideSeconds = 4.5)
        {
            BubbleText.Text = text;
            if (!_settings.IsMiniMode)
            {
                SpeechBubble.Visibility = Visibility.Visible;
            }
            _bubbleHideTimer.Stop();
            if (autoHideSeconds > 0)
            {
                _bubbleHideTimer.Interval = TimeSpan.FromSeconds(autoHideSeconds);
                _bubbleHideTimer.Start();
            }
        }

        private void PlayBounceAnimation(double height = 10)
        {
            var shift = new DoubleAnimationUsingKeyFrames();
            shift.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            shift.KeyFrames.Add(new EasingDoubleKeyFrame(-height, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110))));
            shift.KeyFrames.Add(new EasingDoubleKeyFrame(2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220))));
            shift.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(310))));
            PetBounceShift.BeginAnimation(TranslateTransform.YProperty, shift);

            var sx = new DoubleAnimationUsingKeyFrames();
            sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            sx.KeyFrames.Add(new EasingDoubleKeyFrame(0.92, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
            sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
            sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(310))));
            PetBounceScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);

            var sy = new DoubleAnimationUsingKeyFrames();
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(90))));
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(0.90, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))));
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(310))));
            PetBounceScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        }

        private void OnAgentStateChanged(PetLiveState live)
        {
            _readySettleTimer.Stop();
            _logicalState = string.IsNullOrWhiteSpace(live.State) ? "idle" : live.State;
            SetVisualState(_logicalState);

            string msg = !string.IsNullOrWhiteSpace(live.Detail)
                ? live.Detail
                : _logicalState switch
                {
                    "thinking" => "✦ Sniffing out a plan...",
                    "working" => "⚡ Writing code...",
                    "waiting" => "❓ Waiting for your input!",
                    "ready" => "🎉 Done! *ACHOO!* ✦",
                    "error" => "💧 Hit a snag! *snort*",
                    _ => "*snort* *puff*"
                };

            double hideSec = (_logicalState == "idle" || _logicalState == "ready") ? 6.0 : 0;
            ShowBubble(msg, hideSec);

            if (_logicalState == "ready")
            {
                PlayBounceAnimation(14);
                _readySettleTimer.Start();
            }
            else if (_logicalState == "waiting" || _logicalState == "error")
            {
                PlayBounceAnimation(8);
            }
        }

        private void OnPetCommandReceived(PetCommand cmd)
        {
            string action = cmd.Action.Trim().ToLowerInvariant();
            switch (action)
            {
                case "wake":
                    WakePet();
                    if (!string.IsNullOrWhiteSpace(cmd.Message))
                    {
                        ShowBubble(cmd.Message!, 5.0);
                    }
                    break;
                case "tuck":
                    if (!_settings.IsTucked) ToggleTuck();
                    break;
                case "untuck":
                    if (_settings.IsTucked) ToggleTuck();
                    break;
                case "mini":
                    _settings.IsMiniMode = true;
                    ApplyModeVisuals();
                    _settings.Save(AppPaths.SettingsFile);
                    break;
                case "normal":
                    _settings.IsMiniMode = false;
                    ApplyModeVisuals();
                    _settings.Save(AppPaths.SettingsFile);
                    break;
                case "switch_pet":
                    if (!string.IsNullOrWhiteSpace(cmd.PetId))
                    {
                        SwitchPet(cmd.PetId!);
                    }
                    break;
                case "reload":
                    LoadActivePet(_settings.ActivePetId);
                    RebuildSwitchPetPanel();
                    ShowBubble($"Reloaded {_activePet?.Manifest.Name ?? "pet"}! *snort*", 4.0);
                    break;
                case "emote":
                    string st = string.IsNullOrWhiteSpace(cmd.State) ? "ready" : cmd.State!;
                    PreviewState(st, cmd.Message);
                    break;
                case "open_antigravity":
                    TriggerAntigravityLaunch();
                    break;
                case "open_gemini":
                    TriggerGeminiLaunch(true);
                    break;
            }
        }

        private void WakePet()
        {
            Show();
            if (_settings.IsTucked)
            {
                _settings.IsTucked = false;
                _isTuckedPeeked = false;
                Left = _savedUntuckedLeft;
                _settings.Save(AppPaths.SettingsFile);
            }
            if (_settings.IsMiniMode)
            {
                _settings.IsMiniMode = false;
                ApplyModeVisuals();
                _settings.Save(AppPaths.SettingsFile);
            }

            Topmost = false;
            Topmost = true;
            PlayBounceAnimation(12);
            ShowBubble($"*snort!* Ready to roll! 🫧", 4.0);
            RefreshMenuLabels();
        }

        private void SwitchPet(string petId)
        {
            LoadActivePet(petId);
            _settings.Save(AppPaths.SettingsFile);
            RebuildSwitchPetPanel();
            PlayBounceAnimation(12);
            ShowBubble($"Hi! I'm {_activePet?.Manifest.Name ?? petId}!", 4.5);
        }

        private void PreviewState(string state, string? customMessage = null)
        {
            _readySettleTimer.Stop();
            _logicalState = state;
            SetVisualState(state);
            string msg = !string.IsNullOrWhiteSpace(customMessage)
                ? customMessage!
                : state switch
                {
                    "thinking" => "✦ Sniffing out a plan...",
                    "working" => "⚡ Typing furiously on mini keyboard!",
                    "waiting" => "❓ Waiting on you, boss!",
                    "ready" => "🎉 All done! *ACHOO!* ✦",
                    "error" => "💧 Uh oh... snotty error!",
                    _ => "*snort* *snot bubble wobble*"
                };
            ShowBubble(msg, 5.5);
            PlayBounceAnimation(state == "ready" ? 14 : 7);
            if (state == "ready")
            {
                _readySettleTimer.Start();
            }
        }

        private void TriggerAntigravityLaunch()
        {
            PlayBounceAnimation(10);
            string result = AppLauncher.FocusOrLaunchAntigravity();
            ShowBubble(result, 3.5);
        }

        private void TriggerGeminiLaunch(bool standaloneAppWindow)
        {
            PlayBounceAnimation(14);
            string result = AppLauncher.OpenGemini(standaloneAppWindow);
            ShowBubble(result, 4.0);
        }

        // ================= MOUSE: SINGLE-CLICK, DOUBLE-CLICK, DRAG =================
        private void PetHitBox_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            StopRoaming();
            BeginAnimation(LeftProperty, null);
            BeginAnimation(TopProperty, null);
            GetCursorPos(out _dragStartCursor);
            _grabOffsetDip = e.GetPosition(this);
            _isDragging = false;
            PetHitBox.CaptureMouse();
            e.Handled = true;
        }

        private void PetHitBox_MouseMove(object sender, MouseEventArgs e)
        {
            if (!PetHitBox.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;

            GetCursorPos(out POINT nowPhys);
            Point startDip = PhysicalToDip(_dragStartCursor.X, _dragStartCursor.Y);
            Point nowDip = PhysicalToDip(nowPhys.X, nowPhys.Y);

            if (!_isDragging && (nowDip - startDip).Length > 5.0)
            {
                _isDragging = true;
                _clickTimer.Stop();
                if (_settings.IsTucked)
                {
                    _settings.IsTucked = false;
                    _isTuckedPeeked = false;
                }
            }

            if (_isDragging)
            {
                Left = nowDip.X - _grabOffsetDip.X;
                Top = nowDip.Y - _grabOffsetDip.Y;
            }
        }

        private void PetHitBox_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!PetHitBox.IsMouseCaptured) return;
            PetHitBox.ReleaseMouseCapture();

            if (_isDragging)
            {
                _isDragging = false;
                HandleDropAndEdgeSnap();
                e.Handled = true;
                return;
            }

            if (_settings.IsTucked)
            {
                _settings.IsTucked = false;
                _isTuckedPeeked = false;
                Left = _savedUntuckedLeft;
                RefreshMenuLabels();
            }

            // Debounce single-click vs double-click cleanly
            if (_clickTimer.IsEnabled)
            {
                _clickTimer.Stop();
                TriggerGeminiLaunch(standaloneAppWindow: true);
            }
            else
            {
                _clickTimer.Start();
            }
            e.Handled = true;
        }

        private void SingleClickTimer_Tick(object? sender, EventArgs e)
        {
            _clickTimer.Stop();
            TriggerAntigravityLaunch();
        }

        private void HandleDropAndEdgeSnap()
        {
            GetCursorPos(out POINT dropPhys);
            Point dropDip = PhysicalToDip(dropPhys.X, dropPhys.Y);
            Rect wa = GetWorkAreaDipAtPhysicalPoint(dropPhys);
            var (marginX, topOffset) = GetSpriteBoundsOffsets();
            _lastManualDropUtc = DateTime.UtcNow;

            bool atOuterRight = dropDip.X >= wa.Right - 6 && !HasMonitorAtPhysicalPoint(dropPhys.X + 24, dropPhys.Y);
            bool atOuterLeft = dropDip.X <= wa.Left + 6 && !HasMonitorAtPhysicalPoint(dropPhys.X - 24, dropPhys.Y);

            Top = Clamp(wa.Top - topOffset, wa.Bottom - Height + 24.0, Top);
            if (atOuterRight)
            {
                _settings.TuckedSide = "right";
                _settings.IsTucked = true;
                _savedUntuckedLeft = wa.Right - Width + marginX;
                ApplyTuckedPosition(immediate: true);
                ShowBubble("Tucked away! Hover or click to wake 🫣", 3.5);
            }
            else if (atOuterLeft)
            {
                _settings.TuckedSide = "left";
                _settings.IsTucked = true;
                _savedUntuckedLeft = wa.Left - marginX;
                ApplyTuckedPosition(immediate: true);
                ShowBubble("Tucked away! Hover or click to wake 🫣", 3.5);
            }
            else
            {
                _settings.IsTucked = false;
                Left = Clamp(wa.Left - marginX, wa.Right - Width + marginX, Left);
                _savedUntuckedLeft = Left;
            }

            _settings.Left = Left;
            _settings.Top = Top;
            _settings.Save(AppPaths.SettingsFile);
            PlayBounceAnimation(6);
            RefreshMenuLabels();
        }

        private void PetHitBox_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            _clickTimer.Stop();
            RefreshMenuLabels();
            RebuildSwitchPetPanel();
            ActionMenuPopup.IsOpen = true;
            e.Handled = true;
        }

        private void PetHitBox_MouseEnter(object sender, MouseEventArgs e)
        {
            _isHovering = true;
            if (_settings.IsTucked && !_isDragging && !_isTuckedPeeked)
            {
                _isTuckedPeeked = true;
                Rect wa = GetCurrentWindowWorkAreaDip();
                double peekLeft = _settings.TuckedSide == "left"
                    ? wa.Left - 50
                    : wa.Right - Width + 50;
                AnimateWindowLeft(peekLeft, 160);
            }

            if (_visualState == "idle" && SpeechBubble.Visibility != Visibility.Visible)
            {
                ShowBubble($"Click: Antigravity  •  2×: Gemini", 0);
            }
        }

        private void PetHitBox_MouseLeave(object sender, MouseEventArgs e)
        {
            _isHovering = false;
            if (_settings.IsTucked && _isTuckedPeeked && !ActionMenuPopup.IsOpen)
            {
                _isTuckedPeeked = false;
                ApplyTuckedPosition(immediate: false);
            }

            if (_visualState == "idle")
            {
                _bubbleHideTimer.Stop();
                _bubbleHideTimer.Interval = TimeSpan.FromSeconds(1.2);
                _bubbleHideTimer.Start();
            }
        }

        // ================= MINI PILL DRAG =================
        private void MiniPill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.OriginalSource is FrameworkElement fe && fe is Button) return;
            BeginAnimation(LeftProperty, null);
            BeginAnimation(TopProperty, null);
            GetCursorPos(out _dragStartCursor);
            _grabOffsetDip = e.GetPosition(this);
            _isDraggingMini = true;
            MiniPillView.CaptureMouse();
        }

        private void MiniPill_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDraggingMini || e.LeftButton != MouseButtonState.Pressed) return;
            GetCursorPos(out POINT nowPhys);
            Point nowDip = PhysicalToDip(nowPhys.X, nowPhys.Y);
            Left = nowDip.X - _grabOffsetDip.X;
            Top = nowDip.Y - _grabOffsetDip.Y;
        }

        private void MiniPill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDraggingMini) return;
            _isDraggingMini = false;
            MiniPillView.ReleaseMouseCapture();
            _lastManualDropUtc = DateTime.UtcNow;
            _settings.Left = Left;
            _settings.Top = Top;
            _settings.Save(AppPaths.SettingsFile);
        }

        // ================= TUCK AWAY & ROAMING =================
        private void ToggleTuck()
        {
            _settings.IsTucked = !_settings.IsTucked;
            _isTuckedPeeked = false;
            if (_settings.IsTucked)
            {
                Rect wa = GetCurrentWindowWorkAreaDip();
                var (marginX, _) = GetSpriteBoundsOffsets();
                _savedUntuckedLeft = Clamp(wa.Left - marginX, wa.Right - Width + marginX, Left);
                _settings.TuckedSide = (Left + Width / 2.0) < (wa.Left + wa.Width / 2.0) ? "left" : "right";
                ApplyTuckedPosition(immediate: false);
                ShowBubble("Tucked to edge! Hover anytime 🫣", 3.0);
            }
            else
            {
                AnimateWindowLeft(_savedUntuckedLeft, 180);
                PlayBounceAnimation(10);
                ShowBubble("*snort!* Back on desk!", 3.0);
            }
            _settings.Left = Left;
            _settings.Top = Top;
            _settings.Save(AppPaths.SettingsFile);
            RefreshMenuLabels();
        }

        private void ApplyTuckedPosition(bool immediate)
        {
            Rect wa = GetCurrentWindowWorkAreaDip();
            double tuckedLeft = _settings.TuckedSide == "left"
                ? wa.Left - (Width / 2.0) - 18
                : wa.Right - (Width / 2.0) + 18;
            if (immediate)
            {
                Left = tuckedLeft;
            }
            else
            {
                AnimateWindowLeft(tuckedLeft, 200);
            }
        }

        private void AnimateWindowLeft(double targetLeft, int durationMs)
        {
            var anim = new DoubleAnimation(Left, targetLeft, TimeSpan.FromMilliseconds(durationMs))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (_, _) =>
            {
                BeginAnimation(LeftProperty, null);
                Left = targetLeft;
            };
            BeginAnimation(LeftProperty, anim);
        }

        private void RoamScheduleTimer_Tick(object? sender, EventArgs e)
        {
            if (!_settings.RoamEnabled || _settings.IsTucked || _settings.IsMiniMode ||
                _isDragging || _isHovering || ActionMenuPopup.IsOpen ||
                QuickPromptPanel.Visibility == Visibility.Visible || _visualState != "idle")
            {
                return;
            }

            Rect wa = GetCurrentWindowWorkAreaDip();
            bool recentlyDropped = (DateTime.UtcNow - _lastManualDropUtc) < TimeSpan.FromSeconds(45);
            bool nearBottom = Top >= wa.Bottom - Height - 32;

            // 50% chance (or always when recently dropped / perched mid-screen): cute snort quip without walking away
            if (recentlyDropped || !nearBottom || _rng.NextDouble() < 0.5)
            {
                var quips = _activePet?.Manifest.IdleQuips;
                if (quips != null && quips.Count > 0)
                {
                    ShowBubble(quips[_rng.Next(quips.Count)], 3.8);
                    PlayBounceAnimation(4);
                }
                return;
            }

            var (marginX, _) = GetSpriteBoundsOffsets();
            double delta = _rng.Next(45, 95) * (_rng.Next(2) == 0 ? -1 : 1);
            double minLeft = wa.Left - marginX;
            double maxLeft = wa.Right - Width + marginX;
            double target = Clamp(minLeft, maxLeft, Left + delta);
            if (Math.Abs(target - Left) < 15) return;

            _roamTargetLeft = target;
            _roamSpeedPerTick = target > Left ? 1.8 : -1.8;
            SpriteFacing.ScaleX = target > Left ? 1 : -1;
            _roamingActive = true;
            _roamTickTimer.Start();
        }

        private void RoamTickTimer_Tick(object? sender, EventArgs e)
        {
            if (!_roamingActive || _isDragging || _settings.IsTucked || _visualState != "idle")
            {
                StopRoaming();
                return;
            }

            double next = Left + _roamSpeedPerTick;
            if ((_roamSpeedPerTick > 0 && next >= _roamTargetLeft) ||
                (_roamSpeedPerTick < 0 && next <= _roamTargetLeft))
            {
                Left = _roamTargetLeft;
                StopRoaming();
                _settings.Left = Left;
                _savedUntuckedLeft = Left;
                _settings.Save(AppPaths.SettingsFile);
                return;
            }
            Left = next;
        }

        private void StopRoaming()
        {
            _roamingActive = false;
            _roamTickTimer.Stop();
        }

        // ================= QUICK PROMPT BAR =================
        private void ToggleQuickPrompt()
        {
            if (_settings.IsMiniMode)
            {
                _settings.IsMiniMode = false;
                ApplyModeVisuals();
            }

            if (QuickPromptPanel.Visibility == Visibility.Visible)
            {
                QuickPromptPanel.Visibility = Visibility.Collapsed;
            }
            else
            {
                QuickPromptPanel.Visibility = Visibility.Visible;
                ShowBubble("What should we ask Antigravity?", 0);
                Activate();
                QuickPromptBox.Focus();
            }
        }

        private void CloseQuickPrompt_Click(object sender, RoutedEventArgs e)
        {
            QuickPromptPanel.Visibility = Visibility.Collapsed;
            if (_visualState == "idle") SpeechBubble.Visibility = Visibility.Collapsed;
        }

        private void QuickPromptBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                string prompt = QuickPromptBox.Text;
                QuickPromptBox.Clear();
                QuickPromptPanel.Visibility = Visibility.Collapsed;
                string res = AppLauncher.CopyPromptAndFocusAntigravity(prompt);
                ShowBubble(res, 4.5);
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                QuickPromptPanel.Visibility = Visibility.Collapsed;
                e.Handled = true;
            }
        }

        private void QuickPromptAgy_Click(object sender, RoutedEventArgs e)
        {
            string prompt = QuickPromptBox.Text;
            QuickPromptBox.Clear();
            QuickPromptPanel.Visibility = Visibility.Collapsed;
            ShowBubble(AppLauncher.CopyPromptAndFocusAntigravity(prompt), 4.5);
        }

        private void QuickPromptCli_Click(object sender, RoutedEventArgs e)
        {
            string prompt = QuickPromptBox.Text;
            QuickPromptBox.Clear();
            QuickPromptPanel.Visibility = Visibility.Collapsed;
            ShowBubble(AppLauncher.LaunchQuickPromptInAgyCli(prompt), 4.5);
        }

        // ================= CONTEXT MENU HANDLERS =================
        private void RebuildSwitchPetPanel()
        {
            SwitchPetPanel.Children.Clear();
            var pets = PetBundleLoader.DiscoverPets(AppPaths.PetsDir);
            foreach (var p in pets)
            {
                bool active = _activePet != null && string.Equals(p.Id, _activePet.Manifest.Id, StringComparison.OrdinalIgnoreCase);
                var btn = new Button
                {
                    Content = active ? $"● {p.Name}" : p.Name,
                    Style = (Style)FindResource("ChipBtn"),
                    Tag = p.Id
                };
                if (active)
                {
                    btn.BorderBrush = (SolidColorBrush)new BrushConverter().ConvertFromString("#7EE8FA")!;
                }
                btn.Click += (_, _) =>
                {
                    ActionMenuPopup.IsOpen = false;
                    SwitchPet(p.Id);
                };
                SwitchPetPanel.Children.Add(btn);
            }
        }

        private void RefreshMenuLabels()
        {
            MenuTuckText.Text = _settings.IsTucked
                ? "👋  Untuck Pet from Edge"
                : "🫣  Tuck Away to Screen Edge";
            MenuRoamText.Text = _settings.RoamEnabled
                ? "✓  Desk Roaming Enabled"
                : "    Desk Roaming Disabled";
            MenuStartupText.Text = IsRunAtStartupEnabled()
                ? "✓  Run at Windows Startup"
                : "    Run at Windows Startup";
        }

        private void MenuOpenAntigravity_Click(object sender, RoutedEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            TriggerAntigravityLaunch();
        }

        private void MenuOpenGeminiApp_Click(object sender, RoutedEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            TriggerGeminiLaunch(standaloneAppWindow: true);
        }

        private void MenuOpenGeminiTab_Click(object sender, RoutedEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            TriggerGeminiLaunch(standaloneAppWindow: false);
        }

        private void MenuQuickPrompt_Click(object sender, RoutedEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            ToggleQuickPrompt();
        }

        private void MenuToggleTuck_Click(object sender, RoutedEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            ToggleTuck();
        }

        private void MenuToggleMini_Click(object sender, RoutedEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            ToggleMiniMode();
        }

        private void ToggleMiniMode()
        {
            _settings.IsMiniMode = !_settings.IsMiniMode;
            ApplyModeVisuals();
            _settings.Save(AppPaths.SettingsFile);
        }

        private void MenuToggleRoam_Click(object sender, RoutedEventArgs e)
        {
            _settings.RoamEnabled = !_settings.RoamEnabled;
            if (!_settings.RoamEnabled) StopRoaming();
            _settings.Save(AppPaths.SettingsFile);
            RefreshMenuLabels();
            ShowBubble(_settings.RoamEnabled ? "Roaming ON! *trot trot*" : "Staying put! *snort*", 3.0);
        }

        private void MenuToggleStartup_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupRegKey, writable: true);
                if (key == null) return;
                if (IsRunAtStartupEnabled())
                {
                    key.DeleteValue(StartupValueName, false);
                    ShowBubble("Removed from Windows Startup", 3.0);
                }
                else
                {
                    string exe = Environment.ProcessPath ?? string.Empty;
                    if (!string.IsNullOrEmpty(exe))
                    {
                        key.SetValue(StartupValueName, $"\"{exe}\"");
                        ShowBubble("Added to Windows Startup! ✦", 3.0);
                    }
                }
            }
            catch (Exception ex)
            {
                ShowBubble($"Startup setting failed: {ex.Message}", 4.0);
            }
            RefreshMenuLabels();
        }

        private static bool IsRunAtStartupEnabled()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(StartupRegKey, writable: false);
                return key?.GetValue(StartupValueName) != null;
            }
            catch
            {
                return false;
            }
        }

        private void PreviewAnim_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string st)
            {
                ActionMenuPopup.IsOpen = false;
                PreviewState(st);
            }
        }

        private void MenuQuit_Click(object sender, RoutedEventArgs e)
        {
            ActionMenuPopup.IsOpen = false;
            QuitApp();
        }

        private void QuitApp()
        {
            _settings.Save(AppPaths.SettingsFile);
            _tray?.Dispose();
            _watcher?.Dispose();
            Close();
            Application.Current.Shutdown();
        }

        private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            _animTimer.Stop();
            _clickTimer.Stop();
            _bubbleHideTimer.Stop();
            _readySettleTimer.Stop();
            _roamTickTimer.Stop();
            _roamScheduleTimer.Stop();

            try
            {
                if (_hwndSource != null)
                {
                    UnregisterHotKey(_hwndSource.Handle, HotkeyId);
                    _hwndSource.RemoveHook(WndProc);
                }
            }
            catch
            {
            }

            _tray?.Dispose();
            _watcher?.Dispose();
        }
    }
}
