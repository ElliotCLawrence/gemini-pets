using System;
using System.Drawing;
using System.Windows.Forms;

namespace GeminiPets.Services
{
    public sealed class TrayIconManager : IDisposable
    {
        private readonly NotifyIcon _notifyIcon;
        private readonly Icon _icon;

        public event Action? OpenAntigravityRequested;
        public event Action? OpenGeminiRequested;
        public event Action? WakePetRequested;
        public event Action? ToggleTuckRequested;
        public event Action? ToggleMiniRequested;
        public event Action? QuickPromptRequested;
        public event Action? QuitRequested;

        public TrayIconManager()
        {
            _icon = DefaultPetsGenerator.CreateCletusTrayIcon();
            var menu = new ContextMenuStrip();

            menu.Items.Add("Wake / Show Cletus", null, (_, _) => WakePetRequested?.Invoke());
            menu.Items.Add("Focus / Open Antigravity", null, (_, _) => OpenAntigravityRequested?.Invoke());
            menu.Items.Add("Open Gemini (App Window)", null, (_, _) => OpenGeminiRequested?.Invoke());
            menu.Items.Add("Quick Prompt (Win+Alt+P)", null, (_, _) => QuickPromptRequested?.Invoke());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Tuck Away / Untuck", null, (_, _) => ToggleTuckRequested?.Invoke());
            menu.Items.Add("Toggle Mini Pill Mode", null, (_, _) => ToggleMiniRequested?.Invoke());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Quit Gemini Pets", null, (_, _) => QuitRequested?.Invoke());

            _notifyIcon = new NotifyIcon
            {
                Icon = _icon,
                Text = "Gemini Pets — Cletus the Pug",
                ContextMenuStrip = menu,
                Visible = true
            };
            _notifyIcon.DoubleClick += (_, _) => WakePetRequested?.Invoke();
        }

        public void SetTooltip(string text)
        {
            if (text.Length > 63) text = text.Substring(0, 63);
            _notifyIcon.Text = text;
        }

        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _icon.Dispose();
        }
    }
}
