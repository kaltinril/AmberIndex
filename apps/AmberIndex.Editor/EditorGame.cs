namespace AmberIndex.Editor;

using System;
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
    private SynchronizationContext? _previousContext;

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

        // The editor resumes awaited file access on the caller's context. KNI DesktopGL's game thread has none, so the
        // desktop gets one that runs continuations once per frame. The browser is single-threaded (any continuation runs
        // on the one thread anyway) and its frames stop while the tab is hidden, so it gets none: work queued for the next
        // frame would wait, and the context would outlive the game on the page's only thread.
        if (!OperatingSystem.IsBrowser())
        {
            _previousContext = SynchronizationContext.Current;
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
            if (_gameLoop is not null && ReferenceEquals(SynchronizationContext.Current, _gameLoop))
            {
                SynchronizationContext.SetSynchronizationContext(_previousContext);
                _gameLoop = null;
            }
        }

        base.Dispose(disposing);
    }
}
