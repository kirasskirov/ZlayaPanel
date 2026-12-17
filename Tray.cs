namespace ZlayaPanel;

/// <summary>Значок в области уведомлений: программа продолжает работать в фоне.</summary>
internal sealed class Tray : IDisposable
{
    private readonly System.Windows.Forms.NotifyIcon _icon;

    public Tray(Action open, Action sound, Action exit)
    {
        System.Drawing.Icon? icon = null;
        try
        {
            string? exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe)) icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
        }
        catch { }

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Открыть «Злую панель»", null, (_, _) => open());
        menu.Items.Add("Звук", null, (_, _) => sound());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => exit());

        _icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = icon ?? System.Drawing.SystemIcons.Application,
            Text = "Злая панель",
            Visible = true,
            ContextMenuStrip = menu
        };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == System.Windows.Forms.MouseButtons.Left) open();
        };
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }
}
