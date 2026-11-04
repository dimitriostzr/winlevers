using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using WinLevers.Presentation.ViewModels;

namespace WinLevers.Presentation.Home;

/// <summary>A page pinned to Home.</summary>
/// <param name="Key">What it is saved as: "page:FirewallConnections" or "lever:permission.camera".</param>
/// <param name="Title">The page's name.</param>
/// <param name="Area">The area it is in.</param>
/// <param name="Glyph">Its icon.</param>
public sealed record ShortcutItem(string Key, string Title, string Area, string Glyph);

/// <summary>The pages the user pinned to Home, to get to them in one click.</summary>
/// <remarks>
/// Saved as keys rather than titles, so a shortcut survives a page being
/// renamed; a key whose page no longer exists is skipped, not shown broken.
/// </remarks>
public sealed partial class Shortcuts : ObservableObject
{
    private readonly ShellViewModel _shell;
    private readonly Func<List<string>> _keys;
    private readonly Action _save;

    /// <summary>Creates the list over the saved keys.</summary>
    public Shortcuts(ShellViewModel shell, Func<List<string>> keys, Action save)
    {
        _shell = shell;
        _keys = keys;
        _save = save;

        // The shell builds its pages on its first scan, after Home exists,
        // again on every rescan, and when an area is turned on or off; a key
        // only finds its page once it is there. Read when the pages are all
        // built, not as each is added, so the list does not empty and refill
        // while they are rebuilt. A shortcut to a page turned off is kept,
        // unshown, and comes back with the page.
        _shell.PagesChanged += (_, _) => Refresh();

        Refresh();
    }

    /// <summary>The pinned pages, in the order they were pinned.</summary>
    public ObservableCollection<ShortcutItem> Pinned { get; } = [];

    /// <summary>Whether nothing is pinned.</summary>
    public bool IsEmpty => Pinned.Count == 0;

    /// <summary>What a page is saved as.</summary>
    public static string KeyOf(LensViewModel lens) => lens.Lever is { } lever ? $"lever:{lever.Id}" : $"page:{lens.Kind}";

    /// <summary>Every page that can be pinned, by area, each saying whether it is pinned already.</summary>
    /// <remarks>
    /// The menu lists pinned pages too, ticked, so a page never seems to have
    /// vanished from it: it is on Home, and unticking it takes it off.
    /// </remarks>
    public IReadOnlyList<IGrouping<string, (ShortcutItem Item, bool Pinned)>> All()
    {
        var pinned = _keys().ToHashSet(StringComparer.Ordinal);

        return
        [
            .. _shell.Lenses
                .Where(l => l.Kind != LensKind.Home)
                .Select(l => (Item: ItemFor(l), Pinned: pinned.Contains(KeyOf(l))))
                .GroupBy(i => i.Item.Area),
        ];
    }

    /// <summary>Pins a page.</summary>
    public void Add(string key)
    {
        var keys = _keys();

        if (!keys.Contains(key, StringComparer.Ordinal) && Find(key) is not null)
        {
            keys.Add(key);
            _save();
            Refresh();
        }
    }

    /// <summary>Unpins a page.</summary>
    public void Remove(string key)
    {
        if (_keys().Remove(key))
        {
            _save();
            Refresh();
        }
    }

    /// <summary>Opens a pinned page.</summary>
    public void Open(string key)
    {
        if (Find(key) is { } lens)
        {
            _shell.SelectedLens = lens;
        }
    }

    /// <summary>Rebuilds the list from the saved keys; pages that no longer exist are left out.</summary>
    public void Refresh()
    {
        var items = _keys()
            .Select(Find)
            .OfType<LensViewModel>()
            .Select(ItemFor)
            .ToList();

        // A rescan finds the same pages; leave the tiles alone then.
        if (items.SequenceEqual(Pinned))
        {
            return;
        }

        Pinned.Clear();

        foreach (var item in items)
        {
            Pinned.Add(item);
        }

        OnPropertyChanged(nameof(IsEmpty));
    }

    private LensViewModel? Find(string key) => _shell.Lenses.FirstOrDefault(l => KeyOf(l) == key);

    private ShortcutItem ItemFor(LensViewModel lens)
    {
        var area = _shell.MainSections.Concat(_shell.FooterSections).FirstOrDefault(s => s.Kind == lens.Section)?.Title ?? string.Empty;
        return new ShortcutItem(KeyOf(lens), lens.Title, area, lens.Glyph);
    }
}
