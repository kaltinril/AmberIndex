namespace AmberIndex.Editor;

using AmberIndex.Editor.Screens;
using Gum;
using Gum.Forms.Controls;
using Microsoft.Xna.Framework;

/// <summary>The editor's KNI game, shared by the desktop and browser heads.</summary>
public sealed class EditorGame : Game
{
    private readonly GraphicsDeviceManager _graphics;

    public EditorGame()
    {
        _graphics = new GraphicsDeviceManager(this);
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
        Window.Title = "AmberIndex Editor";
    }

    private static GumService GumUI => GumService.Default;

    protected override void Initialize()
    {
        GumUI.Initialize(this, "GumProject/GumProject.gumj");
        new MainScreen().AddToRoot();

        base.Initialize();
    }

    protected override void Update(GameTime gameTime)
    {
        GumUI.Update(gameTime);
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
