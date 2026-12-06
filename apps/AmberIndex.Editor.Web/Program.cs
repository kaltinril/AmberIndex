namespace AmberIndex.Editor.Web;

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Shell;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

/// <summary>
/// The browser head: the editor's <see cref="MainView"/> in Avalonia's single-view lifetime, drawn into index.html's
/// <c>out</c> element, opening and saving through the browser (<see cref="BrowserFilePicker"/>).
/// </summary>
internal static class Program
{
    // A dropped file is read here, so it is held to the size the editor opens (PickedFileReader).
    private static async Task<bool> OpenDroppedAsync(IStorageItem item, PickerFileAccess files, MainViewModel viewModel)
    {
        if (item is not IStorageFile file)
        {
            return false;
        }

        var properties = await file.GetBasicPropertiesAsync();
        var content = await PickedFileReader.ReadAsync(properties.Size, file.OpenReadAsync, EditorViewModel.MaxFileSize, CancellationToken.None);
        if (content is null)
        {
            viewModel.Toasts.Show(ToastKind.Error, PickedFileReader.TooLargeMessage(file.Name));
            return false;
        }

        return await files.OpenDroppedAsync(new PickedFile(file.Name, content, null), viewModel.OpenAsync);
    }

    private static Task Main() => AppBuilder.Configure<App>()
        .WithInterFont()
        .AfterSetup(builder => ((ISingleViewApplicationLifetime)builder.Instance!.ApplicationLifetime!).MainView = CreateView())
        .StartBrowserAppAsync("out");

    private static MainView CreateView()
    {
        var view = new MainView();
        var files = new PickerFileAccess(new BrowserFilePicker(() => TopLevel.GetTopLevel(view)));
        var viewModel = new MainViewModel(files);
        view.DataContext = viewModel;

        // Closing or reloading the tab is the browser's way of closing the window, which asks first on the desktop; a
        // page can only ask with the browser's own fixed question.
        UnsavedChanges.Observe(viewModel.Editor, BrowserFiles.SetUnsavedChanges);

        // The tab's title names the file and marks unsaved changes, as the desktop window's does.
        BrowserShell.SetTitle(viewModel.WindowTitle);
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.WindowTitle))
            {
                BrowserShell.SetTitle(viewModel.WindowTitle);
            }
        };

        AttachShell(view, files, viewModel);
        return view;
    }

    // Settings in local storage (the theme; no recent files in a browser), Cmd or Ctrl as the page's system uses, the
    // standard shortcuts kept from the browser's own defaults (save page, open, print, find), and a token file dropped on
    // the page opened through the toolbar's open (saving it downloads, as a browser gives no handle to a dropped file).
    private static void AttachShell(MainView view, PickerFileAccess files, MainViewModel viewModel)
    {
        var settings = new EditorSettings(new LocalStorageSettingsStore());
        var shell = new EditorShell(
            settings,
            ShortcutPlatform.ForMac(BrowserShell.IsMac()),
            openDroppedAsync: item => OpenDroppedAsync(item, files, viewModel));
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
