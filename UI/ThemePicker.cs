using MonkiClock.Core;

namespace MonkiClock.UI;

/// <summary>
/// The theme choices. Built from <see cref="Theme.Ids"/>, so adding a palette to Theme is enough
/// to make it selectable — the tray submenu and the in-app button both use this.
/// </summary>
internal static class ThemePicker
{
    /// <summary>One item per theme id, with the currently chosen one ticked.</summary>
    public static ToolStripItem[] Items(AppSettings settings)
    {
        var items = new ToolStripItem[Theme.Ids.Count];

        for (int i = 0; i < Theme.Ids.Count; i++)
        {
            string id = Theme.Ids[i];
            var item = new ToolStripMenuItem(Theme.Name(id))
            {
                Checked = string.Equals(settings.Theme, id, StringComparison.OrdinalIgnoreCase),
            };

            var captured = id;
            item.Click += (_, _) => Choose(settings, captured);
            items[i] = item;
        }

        return items;
    }

    /// <summary>"Tema ▸" for the tray menu.</summary>
    public static ToolStripMenuItem Submenu(AppSettings settings)
    {
        var submenu = new ToolStripMenuItem("Tema");
        foreach (var item in Items(settings)) submenu.DropDownItems.Add(item);
        return submenu;
    }

    /// <summary>Standalone menu for the button in the panel's header.</summary>
    public static void Show(Control owner, Point at, AppSettings settings)
    {
        var menu = new ContextMenuStrip();
        MenuTheme.Apply(menu, checkMargin: true);
        foreach (var item in Items(settings)) menu.Items.Add(item);
        menu.Show(owner, at);
    }

    private static void Choose(AppSettings settings, string id)
    {
        settings.Theme = id;
        SettingsStore.Save(settings);
        Theme.Apply(id); // raises Theme.Changed so any open panel/window restyles in place
    }
}
