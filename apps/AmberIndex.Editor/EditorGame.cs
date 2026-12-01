namespace AmberIndex.Editor;

using System.Threading;
using AmberIndex.Editor.Core;
using AmberIndex.Editor.Screens;
using Gum;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework;

/// <summary>The editor's KNI game, shared by the desktop and browser heads.</summary>
public sealed class EditorGame : Game
{
    private readonly GraphicsDeviceManager _graphics;
    private readonly EditorViewModel _editor;
    private EditorView? _view;
    private GameLoopSynchronizationContext? _gameLoop;

    /// <param name="fileAccess">How the head lets the user pick token files.</param>
    public EditorGame(IFileAccess fileAccess)
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = EditorView.LayoutWidth,
            PreferredBackBufferHeight = EditorView.LayoutHeight,
        };
        _editor = new EditorViewModel(fileAccess);
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
        Window.Title = "AmberIndex Editor";
    }

    private static GumService GumUI => GumService.Default;

    protected override void Initialize()
    {
        GumUI.Initialize(this, "GumProject/GumProject.gumj");

        // The editor resumes awaited file access on the caller's context; a host with its own (the browser) keeps it.
        if (SynchronizationContext.Current is null)
        {
            _gameLoop = new GameLoopSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(_gameLoop);
        }

        var screen = new MainScreen();
        screen.AddToRoot();
        _view = new EditorView(screen, _editor);
        _view.Open();

        base.Initialize();
    }

    protected override void Update(GameTime gameTime)
    {
        GumUI.Update(gameTime);
        _gameLoop?.RunPending();
        _view?.Refresh();
        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);
        GumUI.Draw();
        base.Draw(gameTime);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _graphics.Dispose();
        }

        base.Dispose(disposing);
    }
}
