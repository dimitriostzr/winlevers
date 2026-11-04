namespace WinLevers.Presentation;

/// <summary>The search engines the search buttons can use.</summary>
public enum SearchEngine
{
    /// <summary>google.com.</summary>
    Google,

    /// <summary>bing.com.</summary>
    Bing,

    /// <summary>duckduckgo.com, which does not profile searches.</summary>
    DuckDuckGo,

    /// <summary>startpage.com, Google's results without the tracking.</summary>
    Startpage,
}

/// <summary>Builds the address a search button opens in the browser.</summary>
/// <remarks>
/// WinLevers makes no connection of its own here: the button hands the
/// address to the default browser, and only when it is clicked.
/// </remarks>
public static class WebSearch
{
    /// <summary>The search page for a query.</summary>
    public static Uri For(SearchEngine engine, string query)
    {
        var q = Uri.EscapeDataString(string.Join(' ', query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

        return new Uri(engine switch
        {
            SearchEngine.Bing => $"https://www.bing.com/search?q={q}",
            SearchEngine.DuckDuckGo => $"https://duckduckgo.com/?q={q}",
            SearchEngine.Startpage => $"https://www.startpage.com/do/search?q={q}",
            _ => $"https://www.google.com/search?q={q}",
        });
    }

    /// <summary>The engine's name, for the button's tooltip.</summary>
    public static string NameOf(SearchEngine engine) => engine switch
    {
        SearchEngine.DuckDuckGo => "DuckDuckGo",
        _ => engine.ToString(),
    };
}
