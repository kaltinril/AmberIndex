namespace AmberIndex.Editor.Web;

using System.Linq;
using System.Threading.Tasks;
using AmberIndex.Editor.Shell;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

/// <summary>
/// The browser head: the editor's <see cref="MainView"/> in Avalonia's single-view lifetime, drawn into index.html's
/// <c>out</c> element, opening and saving through the browser (<see cref="BrowserFilePicker"/>).
/// </summary>
internal static class Program
{
    private static Task Main() => AppBuilder.Configure<App>()
        .WithInterFont()
        .AfterSetup(builder => ((ISingleViewApplicationLifetime)builder.Instance!.ApplicationLifetime!).MainView = CreateView())
        .StartBrowserAppAsync("out");

    private static MainView CreateView()
    {
        var view = new MainView();
        var viewModel = new MainViewModel(new PickerFileAccess(new BrowserFilePicker(() => TopLevel.GetTopLevel(view))));
        view.DataContext = viewModel;

        // Closing or reloading the tab is the browser's way of closing the window, which asks first on the desktop; a
        // page can only ask with the browser's own fixed question.
        UnsavedChanges.Observe(viewModel.Editor, BrowserFiles.SetUnsavedChanges);

        AttachShell(view);
        return view;
    }

    // Settings in local storage (the theme; no recent files in a browser), Cmd or Ctrl as the page's system uses, and the
    // standard shortcuts kept from the browser's own defaults (save page, open, print, find).
    private static void AttachShell(MainView view)
    {
        var settings = new EditorSettings(new LocalStorageSettingsStore());
        var shell = new EditorShell(settings, ShortcutPlatform.ForMac(BrowserShell.IsMac()));
        EditorShell.SetShell(view, shell);
        BrowserShell.SetReservedShortcuts(BrowserShortcuts.ForStandardCommands(shell.Platform).ToArray());

        var themed = false;
        view.AttachedToVisualTree += (_, _) =>
        {
            if (!themed && TopLevel.GetTopLevel(view) is { } topLevel)
            {
                themed = true;
                ThemePersistence.Attach(topLevel, settings);
            }
        };
    }
}
